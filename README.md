# TIKI-100 Slideshow Creator

A complete slideshow system for the TIKI-100 retro computer, consisting of a modern Windows image converter and a CP/M slideshow viewer.

## Overview

This project allows you to convert modern image files (PNG/JPG) into TIKI-100 compatible format and display them on the vintage Norwegian TIKI-100 computer (or emulator).

## Components

### 1. Windows Image Converter (WPF .NET 9)

A modern Windows application that converts images to TIKI-100 format.

**Location:** `src/`

**Features:**
- Load PNG/JPG images
- Convert to three TIKI-100 graphics modes:
  - 256×256 pixels at 16 colors (with CGA/EGA color palette)
  - 512×256 pixels at 4 colors (grayscale with dithering)
  - 1024×256 pixels at 2 colors (black & white with dithering)
- Aspect ratio preservation with black padding
- Floyd-Steinberg dithering for 2 and 4 color modes
- Pixel packing (4-bit, 2-bit, 1-bit per pixel) for authentic TIKI-100 format
- Preview converted images
- Build slideshow collections
- Export as binary files ready for TIKI-100

**Technology:**
- C# .NET 9
- WPF (Windows Presentation Foundation)
- Visual Studio 2022 solution: `src/TikiSlideshow.sln`

**Projects:**
- `ImageViewer` - Main WPF application
- `ImageConverter` - Core conversion library

**Build:**
```powershell
cd src
dotnet build TikiSlideshow.sln
# Or open in Visual Studio 2022
```

**Run:**
```powershell
cd src\ImageViewer
dotnet run
```

### 2. TIKI-100 Slideshow Viewer (CP/M)

A CP/M program that runs on the TIKI-100 to display slideshow images.

**Location:** `tiki/src/`

**Features:**
- Searches for SLIDE*.BIN files on disk
- Reports number of slideshow files found
- Written in C, compiled with z88dk for CP/M

**Technology:**
- C language
- z88dk compiler toolchain (targets CP/M on TIKI-100)
- Runs on TIKI-100 CP/M or emulator

**Build:**
```powershell
.\build.ps1
```

**Deploy to Emulator:**
```powershell
.\deploy.ps1
```

This copies `workbase.dsk` to `work.dsk`, adds `SLIDES.COM`, and launches the TIKI-100 emulator.

**Usage on TIKI-100:**
```
A> SLIDES
```

## File Format

Slideshow files are saved as `SLIDE001.BIN`, `SLIDE002.BIN`, etc. in the `output` folder.

### Binary Format Structure:

```
Header:
- Byte 0: Image type (1=256×256/16col, 2=512×256/4col, 3=1024×256/2col)
- Byte 1: Color count (16, 4, or 2)
- Bytes 2-49: RGB color palette (only for 16-color mode, 3 bytes × 16 colors)

Data:
- Packed pixel data in TIKI-100 format:
  - 16 colors: 4 bits/pixel, 2 pixels/byte (32,768 bytes)
  - 4 colors: 2 bits/pixel, 4 pixels/byte (32,768 bytes)
  - 2 colors: 1 bit/pixel, 8 pixels/byte (32,768 bytes)
```

Pixel packing follows the TIKI-100 video format specification:
- Most significant bits = leftmost pixel
- Sequential rows in memory
- See: https://www.djupdal.org/tiki/tekniskedok/video.txt

## Workflow

1. **Create Slideshow (Windows)**
   - Open the Image Viewer application
   - Load a PNG/JPG image
   - Select resolution/color mode
   - Click "Convert" to preview
   - Click the arrow (➤) button to add to slideshow
   - Repeat for more images
   - Click "Make Slideshow" to export

2. **View on TIKI-100**
   - Copy .BIN files from `output/` folder to TIKI-100 disk
   - Boot TIKI-100 (or emulator)
   - Run `SLIDES` command

## Prerequisites

### For Windows Application:
- .NET 9 SDK
- Windows 10/11
- Visual Studio 2022 (optional)

### For TIKI-100 Development:
- z88dk compiler (installed at `C:\z88dk`)
- PowerShell
- TIKI-100 emulator (`tikiemul.exe`)

## Project Structure

```
Tiki-Slideshow/
├── src/                      # Windows .NET application
│   ├── TikiSlideshow.sln    # Visual Studio solution
│   ├── ImageViewer/         # WPF UI application
│   └── ImageConverter/      # Core conversion library
├── tiki/                     # TIKI-100 CP/M program
│   ├── src/
│   │   └── slides.c         # Main C source
│   └── build/               # Compiled output
├── dsk/                      # Disk images
│   ├── workbase.dsk         # Base CP/M disk
│   └── work.dsk             # Working disk (generated)
├── build.ps1                # Build TIKI program
├── deploy.ps1               # Deploy to emulator
├── tikiemul.exe             # TIKI-100 emulator
├── tikiemul.ini             # Emulator config
└── tiki.rom                 # TIKI-100 ROM
```

## Color Palette (16-color mode)

Standard CGA/EGA palette:
1. Black (0,0,0)
2. Blue (0,0,170)
3. Green (0,170,0)
4. Cyan (0,170,170)
5. Red (170,0,0)
6. Magenta (170,0,170)
7. Brown (170,85,0)
8. Light Gray (170,170,170)
9. Dark Gray (85,85,85)
10. Light Blue (85,85,255)
11. Light Green (85,255,85)
12. Light Cyan (85,255,255)
13. Light Red (255,85,85)
14. Light Magenta (255,85,255)
15. Yellow (255,255,85)
16. White (255,255,255)

## Credits

- **TIKI-100 Computer**: Norwegian home computer from the early 1980s
- **Emulator**: Djupdal TIKI-100 emulator
- **z88dk**: Cross-compiler for Z80-based systems
- **Arctic Retro**: © 2026

## License

This project is for educational and retro computing purposes.

## References

- TIKI-100 Video System Documentation: https://www.djupdal.org/tiki/tekniskedok/video.txt
- z88dk Documentation: https://github.com/z88dk/z88dk
