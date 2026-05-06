# TIKI-100 Slideshow Creator

A slideshow creator program for the TIKI-100 retro computer, consisting of a modern Windows image converter and a native CP/M slideshow viewer.

© 2026 Arctic Retro

## Overview

Convert modern image files (PNG, JPG, BMP) into TIKI-100 compatible slideshows and display them on the vintage Norwegian TIKI-100 computer or emulator. The Windows application creates a ready-to-use CP/M disk image — no command-line tools required.

![TIKI-100 Slideshow Creator](img/1.png)

## Quick Start

1. Run `ImageViewer.exe`
2. Click **Select...** to choose a base DSK file (use `workbase.dsk`)
3. Load an image, choose a graphics mode, click **Convert**, then click **➤** to add to the slideshow
4. Repeat for more images (try the included `example_slides/` folder)
5. Click **Make Slideshow** — saves a `TIKI Slideshow.dsk` file
6. Boot the DSK in the TIKI-100 emulator and type `SLIDES`

## Graphics Modes

| Mode | Resolution | Colors | Bits/pixel |
|------|-----------|--------|------------|
| 1 | 256×256 | 16 (CGA palette) | 4 |
| 2 | 512×256 | 4 (grayscale) | 2 |
| 3 | 1024×256 | 2 (black & white) | 1 |

All modes produce 32,768 bytes of pixel data (128 bytes/row × 256 rows). Modes 2 and 3 use Floyd-Steinberg dithering. Images are resized with aspect ratio preservation and black padding.

| Mode 1 — 16 colors | Mode 2 — 4 grayscale | Mode 3 — black & white |
|---|---|---|
| ![Mode 1](img/2.png) | ![Mode 2](img/3.png) | ![Mode 3](img/4.png) |

![Color test card — Mode 1](img/5.png)

## Slideshow Controls

| Key | Action |
|-----|--------|
| Space | Next slide |
| Q | Quit to CP/M |

Slides auto-advance every ~10 seconds and cycle continuously.

## Building from Source

### Prerequisites

- **Windows app**: .NET 9 SDK (or use the pre-built self-contained exe in releases)
- **Z80 compiler**: [z88dk](https://github.com/z88dk/z88dk) installed at `C:\z88dk`
- **Emulator**: `tikiemul.exe` (Djupdal TIKI-100 emulator)

### Build

```powershell
.\build.ps1          # Builds both slides.com (Z80) and ImageViewer.exe (Windows)
.\build.ps1 -Clean   # Clean build outputs first
.\build.ps1 -Verbose # Show full compiler output
```

### Deploy

```powershell
.\deploy.ps1         # Creates work.dsk, assembles build/ folder, launches emulator
.\deploy.ps1 -NoLaunch -NoBuild   # Deploy only, no build or emulator launch
```

The `build/` folder contains the distribution:

```
build/
├── ImageViewer.exe     # Windows app (self-contained, no .NET required)
├── slides.com          # CP/M slideshow viewer
├── tikiemul.exe        # TIKI-100 emulator
├── tikiemul.ini        # Emulator configuration
├── tiki.rom            # TIKI-100 ROM image
├── workbase.dsk        # Base CP/M disk image
└── example_slides/     # Sample images to try
```

## File Format

Slide files (`SLIDE001.BIN`, `SLIDE002.BIN`, ...) use this binary format:

```
Offset  Size    Description
0       1       Image type (1, 2, or 3)
1       1       Color count (16, 4, or 2)
2-49    48      RGB palette (type 1 only: 3 bytes × 16 colors)
2/50    32768   Packed pixel data (LSB-first within each byte)
```

Pixel packing is LSB-first to match the TIKI-100 video hardware — pixel 0 occupies the lowest bits of each byte.

## Project Structure

```
Tiki-Slideshow/
├── src/ImageViewer/        # Windows WPF application + image converter
├── tiki/src/slides.c       # Z80 CP/M slideshow viewer
├── dsk/workbase.dsk        # Base CP/M 400K disk image
├── build/                  # Distribution folder (output of build.ps1)
├── build.ps1               # Build script (Z80 + Windows)
├── deploy.ps1              # Deploy and distribution script
├── extract_dsk.ps1         # DSK image extraction utility
├── tikiemul.exe            # TIKI-100 emulator
├── tikiemul.ini            # Emulator configuration
└── tiki.rom                # TIKI-100 ROM
```

## Technical Details

### TIKI-100 Hardware

- **CPU**: Z80 at 4 MHz, 64 KB RAM
- **Video**: Bitmap-only, 32,768 bytes VRAM bank-switched via port 0x1C
- **Disk**: CP/M 2.2, 400K floppy (2KB blocks, 40 tracks, double-sided)
- **Origin**: Norwegian home/educational computer, early 1980s

### CP/M Disk Writer

The `CpmDiskWriter` class handles CP/M 2.2 disk image creation directly — adding files with correct directory entries, block allocation, and multi-extent support for files larger than 16 blocks (32 KB).

## References

- [TIKI-100 Video Documentation](https://www.djupdal.org/tiki/tekniskedok/video.txt)
- [z88dk — Z80 Development Kit](https://github.com/z88dk/z88dk)
- [Djupdal TIKI-100 Emulator](https://www.djupdal.org/tiki/)

(C) 2026 Arctic Retro / Tommy Ovesen