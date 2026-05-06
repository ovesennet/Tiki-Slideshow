/* TIKI-100 Slideshow Viewer
 * Displays .bin slideshow images created by the Windows converter
 *
 * File format:
 *   Byte 0:    Image type (1=256x256/16col, 2=512x256/4col, 3=1024x256/2col)
 *   Byte 1:    Color count (16, 4, or 2)
 *   Bytes 2-49: RGB palette (16-color mode only, 3 bytes x 16 colors)
 *   Remainder:  Packed pixel data (32768 bytes)
 *
 * TIKI-100 video hardware:
 *   Port 0x0C: Mode register (bits 4-5 = resolution, bit 7 + bits 0-3 = palette write)
 *   Port 0x14: Color register (bits 5-7=R, 2-4=G, 0-1=B, INVERTED)
 *   Port 0x1C: System register (bits 2-3 map VRAM to 0x0000-0x7FFF)
 *   VRAM: 128 bytes/line x 256 lines = 32768 bytes
 *
 * Memory map (runtime):
 *   0x0100-0x26CF: Code + BSS (from linker)
 *   0x2700-0xA7FF: File read buffer (33024 bytes, holds entire slide file)
 *   0xA800-0xA81F: VRAM trampoline code (28 bytes of Z80 machine code)
 *   0xA820-0xA827: Trampoline parameters (src, dest, len, sysreg shadow)
 *   0xA900-0xA97F: VRAM staging buffer (128 bytes)
 *   0xA980-0xBB80: Stack (~4.5KB)
 */

#include <stdio.h>
#include <string.h>
#include <cpm.h>
#include <arch/tiki100.h>

#define CURSOR_BLINK_VECTOR 0xF057

/* CP/M BDOS function numbers */
#define B_CONIO    6
#define B_OPEN    15
#define B_CLOSE   16
#define B_SFIRST  17
#define B_SNEXT   18
#define B_READ    20
#define B_SETDMA  26

#define MAX_SLIDES 32
#define VRAM_SIZE  32768U
#define CPM_REC    128
#define HDR_BASE   2
#define PAL_SIZE   48
#define MAX_FILE   32818U  /* max file size: 2 + 48 + 32768 */

/* File buffer in free memory above BSS (BSS ends ~0x26CF) */
#define FILE_BUF   ((unsigned char *)0x2700)

/* VRAM trampoline — above file buffer (0x2700 + 33024 = 0xA800) */
#define TRAMP_ADDR  0xA800
#define TRAMP_PSRC  0xA820
#define TRAMP_PDST  0xA822
#define TRAMP_PLEN  0xA824
#define TRAMP_PSYS  0xA826
#define STAGING_BUF 0xA900

/* Z80 machine code for VRAM copy trampoline.
 * Reads params from fixed addresses, maps VRAM, copies, restores.
 * Port 0x1C is write-only, so we use a shadow byte at TRAMP_PSYS.
 */
static unsigned char tramp_code[] = {
    0x2A, 0x20, 0xA8,          /* ld hl,(A820h)  ; source       */
    0xED, 0x5B, 0x22, 0xA8,    /* ld de,(A822h)  ; VRAM dest    */
    0xED, 0x4B, 0x24, 0xA8,    /* ld bc,(A824h)  ; byte count   */
    0x3A, 0x26, 0xA8,          /* ld a,(A826h)   ; sysreg shadow*/
    0xF3,                      /* di                            */
    0xF6, 0x08,                /* or 08h         ; set VIRE     */
    0xD3, 0x1C,                /* out (1Ch),a    ; map VRAM     */
    0xED, 0xB0,                /* ldir           ; copy         */
    0x3A, 0x26, 0xA8,          /* ld a,(A826h)   ; sysreg shadow*/
    0xD3, 0x1C,                /* out (1Ch),a    ; unmap VRAM   */
    0xFB,                      /* ei                            */
    0xC9                       /* ret                           */
};

/* CP/M FCB */
typedef struct {
    unsigned char dr;
    char f[8];
    char t[3];
    unsigned char ex, s1, s2, rc;
    unsigned char d[16];
    unsigned char cr;
    unsigned char r0, r1, r2;
} FCB;

static char slides[MAX_SLIDES][12];
static int nslides;
static unsigned char dmabuf[128];
static unsigned char saved_cursor_vec;

static void install_trampoline(void)
{
    memcpy((void *)TRAMP_ADDR, tramp_code, sizeof(tramp_code));
    *(unsigned char *)TRAMP_PSYS = 0x14; /* ROME=1, density=1 */
}

static void vram_write(unsigned char *src, unsigned int dest, unsigned int len)
{
    memcpy((void *)STAGING_BUF, src, len);
    *(unsigned int *)TRAMP_PSRC = STAGING_BUF;
    *(unsigned int *)TRAMP_PDST = dest;
    *(unsigned int *)TRAMP_PLEN = len;
#asm
    call 0xA800
#endasm
}

/* Convert RGB to TIKI-100 format (gr_setpalette inverts internally) */
static unsigned char rgb_to_tiki(unsigned char r, unsigned char g, unsigned char b)
{
    return ((r >> 5) << 5) | ((g >> 5) << 2) | (b >> 6);
}

static void set_palette_16(unsigned char *rgb)
{
    char pal[16];
    int i;
    for (i = 0; i < 16; i++)
        pal[i] = rgb_to_tiki(rgb[i*3], rgb[i*3+1], rgb[i*3+2]);
    gr_setpalette(16, pal);
}

static void set_palette_4(void)
{
    char pal[4];
    pal[0] = rgb_to_tiki(0, 0, 0);
    pal[1] = rgb_to_tiki(85, 85, 85);
    pal[2] = rgb_to_tiki(170, 170, 170);
    pal[3] = rgb_to_tiki(255, 255, 255);
    gr_setpalette(4, pal);
}

static void set_palette_2(void)
{
    char pal[2];
    pal[0] = rgb_to_tiki(0, 0, 0);
    pal[1] = rgb_to_tiki(255, 255, 255);
    gr_setpalette(2, pal);
}

static void find_slides(void)
{
    FCB fcb;
    unsigned char *de;
    int rc, i;

    nslides = 0;
    bdos(B_SETDMA, (int)dmabuf);

    memset(&fcb, 0, sizeof(fcb));
    memcpy(fcb.f, "SLIDE???", 8);
    memcpy(fcb.t, "BIN", 3);

    rc = bdos(B_SFIRST, (int)&fcb);
    while (rc != 0xFF && rc >= 0 && nslides < MAX_SLIDES) {
        de = dmabuf + (rc << 5);
        if ((de[12] & 0xFE) == 0) {  /* first physical extent (EXM=1) */
            for (i = 0; i < 8; i++) slides[nslides][i] = de[1 + i];
            for (i = 0; i < 3; i++) slides[nslides][8 + i] = de[9 + i];
            slides[nslides][11] = 0;
            nslides++;
        }
        rc = bdos(B_SNEXT, (int)&fcb);
    }
}

static void sort_slides(void)
{
    int i, j;
    char tmp[12];
    for (i = 0; i < nslides - 1; i++)
        for (j = 0; j < nslides - 1 - i; j++)
            if (memcmp(slides[j], slides[j+1], 11) > 0) {
                memcpy(tmp, slides[j], 12);
                memcpy(slides[j], slides[j+1], 12);
                memcpy(slides[j+1], tmp, 12);
            }
}

/* Read entire file into FILE_BUF, return bytes read (0 on error) */
static unsigned int read_file(int idx)
{
    FCB fcb;
    unsigned int offset;

    memset(&fcb, 0, sizeof(fcb));
    memcpy(fcb.f, slides[idx], 8);
    memcpy(fcb.t, slides[idx] + 8, 3);

    if (bdos(B_OPEN, (int)&fcb) == 0xFF)
        return 0;

    offset = 0;
    while (offset + CPM_REC <= MAX_FILE + CPM_REC) {
        bdos(B_SETDMA, (int)(FILE_BUF + offset));
        if (bdos(B_READ, (int)&fcb) != 0) break;
        offset += CPM_REC;
    }

    bdos(B_CLOSE, (int)&fcb);
    return offset;
}

static void clear_vram(void)
{
    unsigned char zeros[CPM_REC];
    unsigned int addr;
    memset(zeros, 0, CPM_REC);
    for (addr = 0; addr < VRAM_SIZE; addr += CPM_REC)
        vram_write(zeros, addr, CPM_REC);
}

/* Display one slide — reads header, sets mode, then reads and renders
 * pixel data in 128-byte chunks directly to VRAM. */
static int show_slide(int idx)
{
    FCB fcb;
    unsigned char rec[CPM_REC];
    unsigned char type;
    unsigned int hdrsize, vaddr, nbytes;

    /* Open file */
    memset(&fcb, 0, sizeof(fcb));
    memcpy(fcb.f, slides[idx], 8);
    memcpy(fcb.t, slides[idx] + 8, 3);
    if (bdos(B_OPEN, (int)&fcb) == 0xFF)
        return 0;

    /* Read first record (contains header) */
    bdos(B_SETDMA, (int)rec);
    if (bdos(B_READ, (int)&fcb) != 0) {
        bdos(B_CLOSE, (int)&fcb);
        return 0;
    }

    /* Parse header */
    type = rec[0];
    switch (type) {
        case 1: hdrsize = HDR_BASE + PAL_SIZE; break;
        case 2:
        case 3: hdrsize = HDR_BASE; break;
        default:
            bdos(B_CLOSE, (int)&fcb);
            return 0;
    }

    /* Set graphics mode and palette */
    gr_defmod(4 - type);
    if (type == 1) set_palette_16(rec + 2);
    else if (type == 2) set_palette_4();
    else set_palette_2();

    /* Clear VRAM */
    clear_vram();

    /* Write pixel data from first record (after header) */
    vaddr = 0;
    nbytes = CPM_REC - hdrsize;
    vram_write(rec + hdrsize, vaddr, nbytes);
    vaddr += nbytes;

    /* Read remaining records and write directly to VRAM */
    while (vaddr < VRAM_SIZE) {
        bdos(B_SETDMA, (int)rec);
        if (bdos(B_READ, (int)&fcb) != 0) break;
        nbytes = VRAM_SIZE - vaddr;
        if (nbytes > CPM_REC) nbytes = CPM_REC;
        vram_write(rec, vaddr, nbytes);
        vaddr += nbytes;
    }

    bdos(B_CLOSE, (int)&fcb);
    return 1;
}

static int wait_or_space(void)
{
    unsigned int i, j;
    int ch;
    for (i = 0; i < 2000; i++) {
        ch = bdos(B_CONIO, 0xFF);
        if (ch == ' ') return 0;
        if (ch == 'q' || ch == 'Q') return 1;
        for (j = 0; j < 500; j++)
            ;
    }
    return 0;
}

int main(void)
{
    int i;

    printf("== TIKI-100 Slideshow Viewer (C) 2026 ARCTIC RETRO ==\n");
    printf("== SPACE=Next Slide, Q=Quit                        ==\n\n");
    printf("=====================================================\n\n");
    printf("Searching for slides...\n");

    find_slides();
    if (nslides == 0) {
        printf("No SLIDE*.BIN files found.\n");
        return 1;
    }

    sort_slides();
    printf("Found %d slide(s). Starting...\n", nslides);

    install_trampoline();

    /* Disable cursor blink by patching the blink vector to RET */
    saved_cursor_vec = *(unsigned char *)CURSOR_BLINK_VECTOR;
    *(unsigned char *)CURSOR_BLINK_VECTOR = 0xC9;

    i = 0;
    while (1) {
        if (show_slide(i)) {
            if (wait_or_space()) break;
        }
        i++;
        if (i >= nslides) i = 0;
    }

    gr_defmod(0);          /* back to text mode */
    *(unsigned char *)CURSOR_BLINK_VECTOR = saved_cursor_vec;
    return 0;
}
