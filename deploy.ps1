# deploy.ps1 — Deploy slides.com to TIKI-100 emulator
#
# Copies workbase.dsk to work.dsk, adds slides.com, and boots the
# Djupdal emulator with work.dsk on drive A:.
#
# Usage:
#   .\deploy.ps1              Build (if needed), deploy, launch emulator
#   .\deploy.ps1 -NoLaunch    Deploy only, don't start emulator
#   .\deploy.ps1 -NoBuild     Skip build step

param(
    [switch]$NoLaunch,
    [switch]$NoBuild
)

$ProjectRoot = $PSScriptRoot
$BuildDir    = "$ProjectRoot\tiki\build"
$DskDir      = "$ProjectRoot\dsk"
$EmuExe      = "$ProjectRoot\tikiemul.exe"
$BaseDisk    = "$DskDir\workbase.dsk"
$WorkDisk    = "$DskDir\work.dsk"

$comFile = "$BuildDir\slides.com"
$comName = "SLIDES"

# === TIKI-100 400K DISK PARAMETERS ===
$SECTOR_SIZE       = 512
$SECTORS_PER_TRACK = 10
$SIDES             = 2
$TRACKS            = 40
$BLOCK_SIZE        = 2048
$DIR_ENTRIES       = 128
$RESERVED_TRACKS   = 1
$DIR_ENTRY_SIZE    = 32
$CPM_RECORD_SIZE   = 128
$CPM_EMPTY         = 0xE5
$IMAGE_SIZE        = 409600

$DATA_OFFSET       = $RESERVED_TRACKS * $SIDES * $SECTORS_PER_TRACK * $SECTOR_SIZE
$DIR_SIZE          = $DIR_ENTRIES * $DIR_ENTRY_SIZE
$DIR_BLOCKS        = $DIR_SIZE / $BLOCK_SIZE
$FIRST_DATA_BLOCK  = $DIR_BLOCKS

Write-Host ""
Write-Host "=== TIKI Slideshow Deploy ===" -ForegroundColor Cyan
Write-Host ""

# Step 1: Build if needed
if (-not $NoBuild) {
    & "$ProjectRoot\build.ps1"
    if ($LASTEXITCODE -ne 0) { exit 1 }
}

# Verify .COM exists
if (-not (Test-Path $comFile)) {
    Write-Host "ERROR: $comFile not found. Run build first." -ForegroundColor Red
    exit 1
}

$comBytes = [System.IO.File]::ReadAllBytes($comFile)
Write-Host "Deploying: $comName.COM ($($comBytes.Length) bytes)" -ForegroundColor White

# Step 2: Copy base disk to work disk and add .COM file
if (-not (Test-Path $BaseDisk)) {
    Write-Host "ERROR: Base disk not found: $BaseDisk" -ForegroundColor Red
    exit 1
}
Write-Host "Using base disk: $BaseDisk" -ForegroundColor DarkGray
$disk = [System.IO.File]::ReadAllBytes($BaseDisk)

# === Scan existing directory: mark used blocks, clear old deploy entries ===
$TOTAL_BLOCKS = ($IMAGE_SIZE - $DATA_OFFSET) / $BLOCK_SIZE
$usedBlocks = New-Object bool[] $TOTAL_BLOCKS
$oldSlot = -1

# Helper: check if dir entry name matches a pattern
function Test-DirName($off, [string]$namePattern, [string]$extPattern) {
    for ($i = 0; $i -lt 8; $i++) {
        $p = $namePattern[$i]
        if ($p -ne '?' -and $disk[$off + 1 + $i] -ne [byte][char]$p) { return $false }
    }
    for ($i = 0; $i -lt 3; $i++) {
        $p = $extPattern[$i]
        if ($p -ne '?' -and ($disk[$off + 9 + $i] -band 0x7F) -ne [byte][char]$p) { return $false }
    }
    return $true
}

for ($s = 0; $s -lt $DIR_ENTRIES; $s++) {
    $off = $DATA_OFFSET + ($s * $DIR_ENTRY_SIZE)
    $user = $disk[$off]
    if ($user -eq $CPM_EMPTY -or $user -gt 15) { continue }

    $fnPadCheck = $comName.ToUpper().PadRight(8).Substring(0, 8)

    # Check if this is our SLIDES.COM or a SLIDE???.BIN from a previous deploy
    $isOurCom   = Test-DirName $off $fnPadCheck "COM"
    $isOurSlide = Test-DirName $off "SLIDE???" "BIN"

    if ($isOurCom) {
        $oldSlot = $s
        Write-Host "  Removing old $comName.COM in slot $s" -ForegroundColor DarkGray
        $disk[$off] = $CPM_EMPTY   # mark slot empty
    } elseif ($isOurSlide) {
        $fn = ""; for ($i=0;$i -lt 8;$i++){$fn += [char]($disk[$off+1+$i] -band 0x7F)}
        Write-Host "  Removing old $($fn.Trim()).BIN in slot $s" -ForegroundColor DarkGray
        $disk[$off] = $CPM_EMPTY   # mark slot empty
    } else {
        # Mark blocks used by other files (not ours)
        for ($i = 0; $i -lt 16; $i++) {
            $blk = $disk[$off + 16 + $i]
            if ($blk -gt 0 -and $blk -lt $TOTAL_BLOCKS) {
                $usedBlocks[$blk] = $true
            }
        }
    }
}

$freeCount = ($usedBlocks | Where-Object { -not $_ }).Count
Write-Host "  Disk: $freeCount free blocks of $TOTAL_BLOCKS ($([Math]::Floor($freeCount * $BLOCK_SIZE / 1024))KB free)" -ForegroundColor DarkGray

# Find a free directory slot (reuse old TIKIPAC slot or find empty)
if ($oldSlot -ge 0) {
    $dirSlot = $oldSlot
} else {
    $dirSlot = -1
    for ($s = 0; $s -lt $DIR_ENTRIES; $s++) {
        $off = $DATA_OFFSET + ($s * $DIR_ENTRY_SIZE)
        if ($disk[$off] -eq $CPM_EMPTY) { $dirSlot = $s; break }
    }
    if ($dirSlot -lt 0) {
        Write-Host "ERROR: No free directory slot on disk" -ForegroundColor Red
        exit 1
    }
}

# Find free blocks for our file
$fileSize     = $comBytes.Length
$blocksNeeded = [Math]::Max(1, [Math]::Ceiling($fileSize / $BLOCK_SIZE))
$totalRecords = [Math]::Max(1, [Math]::Ceiling($fileSize / $CPM_RECORD_SIZE))

if ($blocksNeeded -gt 16) {
    Write-Host "ERROR: File too large ($blocksNeeded blocks > 16 max)" -ForegroundColor Red
    exit 1
}

$freeBlocks = @()
for ($b = $FIRST_DATA_BLOCK; $b -lt $TOTAL_BLOCKS; $b++) {
    if (-not $usedBlocks[$b]) { $freeBlocks += $b }
    if ($freeBlocks.Count -ge $blocksNeeded) { break }
}
if ($freeBlocks.Count -lt $blocksNeeded) {
    Write-Host "ERROR: Not enough free blocks ($($freeBlocks.Count) free, need $blocksNeeded)" -ForegroundColor Red
    exit 1
}

# Write directory entry
$fnPad   = $comName.ToUpper().PadRight(8).Substring(0, 8)
$exPad   = "COM".PadRight(3).Substring(0, 3)
$fnBytes = [System.Text.Encoding]::ASCII.GetBytes($fnPad)
$exBytes = [System.Text.Encoding]::ASCII.GetBytes($exPad)

$off = $DATA_OFFSET + ($dirSlot * $DIR_ENTRY_SIZE)
$disk[$off] = 0  # user 0
for ($i = 0; $i -lt 8; $i++) { $disk[$off + 1 + $i] = $fnBytes[$i] }
for ($i = 0; $i -lt 3; $i++) { $disk[$off + 9 + $i] = $exBytes[$i] }
$disk[$off + 12] = 0                        # extent number
$disk[$off + 13] = 0                        # S1
$disk[$off + 14] = 0                        # S2
$disk[$off + 15] = [byte]$totalRecords      # RC

for ($i = 0; $i -lt 16; $i++) {
    if ($i -lt $blocksNeeded) {
        $disk[$off + 16 + $i] = [byte]$freeBlocks[$i]
        $usedBlocks[$freeBlocks[$i]] = $true
    } else {
        $disk[$off + 16 + $i] = 0
    }
}

# Write file data into assigned blocks
for ($b = 0; $b -lt $blocksNeeded; $b++) {
    $blkOff = $DATA_OFFSET + ($freeBlocks[$b] * $BLOCK_SIZE)
    $srcOff = $b * $BLOCK_SIZE
    $count  = [Math]::Min($BLOCK_SIZE, $fileSize - $srcOff)
    if ($count -gt 0) {
        [Array]::Copy($comBytes, $srcOff, $disk, $blkOff, $count)
    }
    for ($i = $count; $i -lt $BLOCK_SIZE; $i++) {
        $disk[$blkOff + $i] = 0x1A
    }
}

Write-Host "  Added: $fnPad.$exPad  ${fileSize}B  ${blocksNeeded}blk  RC=$totalRecords" -ForegroundColor Green

# Step 2b: Add slideshow .BIN files from output/ folder
$outputDir = "$ProjectRoot\output"
if (Test-Path $outputDir) {
    $binFiles = Get-ChildItem "$outputDir\*.bin" -ErrorAction SilentlyContinue | Sort-Object Name
    if ($binFiles.Count -gt 0) {
        Write-Host ""
        Write-Host "Adding slideshow files from output/..." -ForegroundColor White
        foreach ($binFile in $binFiles) {
            $binBytes = [System.IO.File]::ReadAllBytes($binFile.FullName)
            $binName = $binFile.BaseName.ToUpper().PadRight(8).Substring(0, 8)
            $binExt  = $binFile.Extension.TrimStart('.').ToUpper().PadRight(3).Substring(0, 3)

            # Find or reuse directory slot
            $binSlot = -1
            for ($s = 0; $s -lt $DIR_ENTRIES; $s++) {
                $off = $DATA_OFFSET + ($s * $DIR_ENTRY_SIZE)
                $user = $disk[$off]
                if ($user -eq $CPM_EMPTY) { continue }
                $fnMatch2 = $true
                for ($i = 0; $i -lt 8; $i++) {
                    if ($disk[$off + 1 + $i] -ne [byte][char]$binName[$i]) { $fnMatch2 = $false; break }
                }
                if ($fnMatch2) {
                    for ($i = 0; $i -lt 3; $i++) {
                        if ($disk[$off + 9 + $i] -ne [byte][char]$binExt[$i]) { $fnMatch2 = $false; break }
                    }
                }
                if ($fnMatch2) {
                    # Free old blocks
                    for ($i = 0; $i -lt 16; $i++) {
                        $blk = $disk[$off + 16 + $i]
                        if ($blk -gt 0 -and $blk -lt $TOTAL_BLOCKS) { $usedBlocks[$blk] = $false }
                    }
                    $binSlot = $s
                    break
                }
            }
            if ($binSlot -lt 0) {
                for ($s = 0; $s -lt $DIR_ENTRIES; $s++) {
                    $off = $DATA_OFFSET + ($s * $DIR_ENTRY_SIZE)
                    if ($disk[$off] -eq $CPM_EMPTY) { $binSlot = $s; break }
                }
            }
            if ($binSlot -lt 0) {
                Write-Host "  WARNING: No free directory slot for $($binFile.Name)" -ForegroundColor Yellow
                continue
            }

            $binFileSize = $binBytes.Length
            $binBlocksNeeded = [Math]::Max(1, [Math]::Ceiling($binFileSize / $BLOCK_SIZE))
            $binTotalRecords = [Math]::Max(1, [Math]::Ceiling($binFileSize / $CPM_RECORD_SIZE))

            # Handle multi-extent files (>16KB need multiple directory entries)
            if ($binBlocksNeeded -gt 16) {
                # With 2KB blocks, EXM=1: each dir entry covers 2 logical extents (32KB)
                # EX field must increment by (EXM+1)=2 per physical extent
                $EXM = 1
                $RECS_PER_EXTENT = 16 * ($BLOCK_SIZE / $CPM_RECORD_SIZE)  # 256
                $extents = [Math]::Ceiling($binBlocksNeeded / 16)
                $remainBlocks = $binBlocksNeeded
                $remainRecords = $binTotalRecords
                $srcOffset = 0
                for ($ext = 0; $ext -lt $extents; $ext++) {
                    $extBlocks = [Math]::Min(16, $remainBlocks)
                    $recsInExtent = [Math]::Min($RECS_PER_EXTENT, $remainRecords)
                    # RC = records in the highest logical extent (mod 128; 0→128 = full)
                    $extRC = $recsInExtent % 128
                    if ($extRC -eq 0 -and $recsInExtent -gt 0) { $extRC = 128 }
                    # EX: base = ext * (EXM+1), plus EXM low bits indicating which
                    # logical extents have data. With EXM=1, low bit=1 if >128 records.
                    $logExtUsed = [Math]::Ceiling($recsInExtent / 128)
                    $exValue = $ext * ($EXM + 1) + ($logExtUsed - 1)

                    # Find slot for this extent
                    if ($ext -eq 0) {
                        $eslot = $binSlot
                    } else {
                        $eslot = -1
                        for ($s = 0; $s -lt $DIR_ENTRIES; $s++) {
                            $off = $DATA_OFFSET + ($s * $DIR_ENTRY_SIZE)
                            if ($disk[$off] -eq $CPM_EMPTY) { $eslot = $s; break }
                        }
                        if ($eslot -lt 0) {
                            Write-Host "  WARNING: No free directory slot for extent $ext of $($binFile.Name)" -ForegroundColor Yellow
                            break
                        }
                    }

                    # Find free blocks
                    $extFreeBlocks = @()
                    for ($b = $FIRST_DATA_BLOCK; $b -lt $TOTAL_BLOCKS; $b++) {
                        if (-not $usedBlocks[$b]) { $extFreeBlocks += $b }
                        if ($extFreeBlocks.Count -ge $extBlocks) { break }
                    }
                    if ($extFreeBlocks.Count -lt $extBlocks) {
                        Write-Host "  WARNING: Not enough free blocks for $($binFile.Name)" -ForegroundColor Yellow
                        break
                    }

                    # Write directory entry
                    $off = $DATA_OFFSET + ($eslot * $DIR_ENTRY_SIZE)
                    $disk[$off] = 0
                    $fnB = [System.Text.Encoding]::ASCII.GetBytes($binName)
                    $exB = [System.Text.Encoding]::ASCII.GetBytes($binExt)
                    for ($i = 0; $i -lt 8; $i++) { $disk[$off + 1 + $i] = $fnB[$i] }
                    for ($i = 0; $i -lt 3; $i++) { $disk[$off + 9 + $i] = $exB[$i] }
                    $disk[$off + 12] = [byte]$exValue  # EX: 1 for full first extent (EXM=1)
                    $disk[$off + 13] = 0
                    $disk[$off + 14] = 0
                    $disk[$off + 15] = [byte]$extRC
                    for ($i = 0; $i -lt 16; $i++) {
                        if ($i -lt $extBlocks) {
                            $disk[$off + 16 + $i] = [byte]$extFreeBlocks[$i]
                            $usedBlocks[$extFreeBlocks[$i]] = $true
                        } else {
                            $disk[$off + 16 + $i] = 0
                        }
                    }

                    # Write data
                    for ($b = 0; $b -lt $extBlocks; $b++) {
                        $blkOff = $DATA_OFFSET + ($extFreeBlocks[$b] * $BLOCK_SIZE)
                        $srcOff2 = $srcOffset + ($b * $BLOCK_SIZE)
                        $count2 = [Math]::Min($BLOCK_SIZE, $binFileSize - $srcOff2)
                        if ($count2 -gt 0) {
                            [Array]::Copy($binBytes, $srcOff2, $disk, $blkOff, $count2)
                        }
                        for ($i = $count2; $i -lt $BLOCK_SIZE; $i++) {
                            $disk[$blkOff + $i] = 0x1A
                        }
                    }

                    $srcOffset += $extBlocks * $BLOCK_SIZE
                    $remainBlocks -= $extBlocks
                    $remainRecords -= $recsInExtent
                }
                if ($remainBlocks -eq 0) {
                    Write-Host "  Added: $binName.$binExt  ${binFileSize}B  ${binBlocksNeeded}blk  ($extents extents)" -ForegroundColor Green
                } else {
                    Write-Host "  INCOMPLETE: $binName.$binExt (ran out of space)" -ForegroundColor Yellow
                }
            } else {
                # Single extent (<=16 blocks)
                $binFreeBlocks = @()
                for ($b = $FIRST_DATA_BLOCK; $b -lt $TOTAL_BLOCKS; $b++) {
                    if (-not $usedBlocks[$b]) { $binFreeBlocks += $b }
                    if ($binFreeBlocks.Count -ge $binBlocksNeeded) { break }
                }
                if ($binFreeBlocks.Count -lt $binBlocksNeeded) {
                    Write-Host "  WARNING: Not enough free blocks for $($binFile.Name)" -ForegroundColor Yellow
                    continue
                }

                $off = $DATA_OFFSET + ($binSlot * $DIR_ENTRY_SIZE)
                $disk[$off] = 0
                $fnB = [System.Text.Encoding]::ASCII.GetBytes($binName)
                $exB = [System.Text.Encoding]::ASCII.GetBytes($binExt)
                for ($i = 0; $i -lt 8; $i++) { $disk[$off + 1 + $i] = $fnB[$i] }
                for ($i = 0; $i -lt 3; $i++) { $disk[$off + 9 + $i] = $exB[$i] }
                $disk[$off + 12] = 0
                $disk[$off + 13] = 0
                $disk[$off + 14] = 0
                $disk[$off + 15] = [byte]$binTotalRecords
                for ($i = 0; $i -lt 16; $i++) {
                    if ($i -lt $binBlocksNeeded) {
                        $disk[$off + 16 + $i] = [byte]$binFreeBlocks[$i]
                        $usedBlocks[$binFreeBlocks[$i]] = $true
                    } else {
                        $disk[$off + 16 + $i] = 0
                    }
                }

                for ($b = 0; $b -lt $binBlocksNeeded; $b++) {
                    $blkOff = $DATA_OFFSET + ($binFreeBlocks[$b] * $BLOCK_SIZE)
                    $srcOff2 = $b * $BLOCK_SIZE
                    $count2 = [Math]::Min($BLOCK_SIZE, $binFileSize - $srcOff2)
                    if ($count2 -gt 0) {
                        [Array]::Copy($binBytes, $srcOff2, $disk, $blkOff, $count2)
                    }
                    for ($i = $count2; $i -lt $BLOCK_SIZE; $i++) {
                        $disk[$blkOff + $i] = 0x1A
                    }
                }
                Write-Host "  Added: $binName.$binExt  ${binFileSize}B  ${binBlocksNeeded}blk  RC=$binTotalRecords" -ForegroundColor Green
            }
        }
    } else {
        Write-Host "No .bin files found in output/ folder." -ForegroundColor Yellow
    }
} else {
    Write-Host "No output/ folder found. Skipping slideshow files." -ForegroundColor DarkGray
}

# Save disk image
[System.IO.File]::WriteAllBytes($WorkDisk, $disk)
Write-Host ""
Write-Host "Saved: $WorkDisk" -ForegroundColor Green

# Step 3: Assemble distribution build folder
$DistDir = "$ProjectRoot\build"
Write-Host ""
Write-Host "Assembling build folder: $DistDir" -ForegroundColor Cyan

if (-not (Test-Path $DistDir)) { New-Item -ItemType Directory -Path $DistDir | Out-Null }

# Windows app
$winPublishDir = "$BuildDir\..\build\win"
$winExe = "$winPublishDir\ImageViewer.exe"
if (Test-Path $winExe) {
    Copy-Item $winExe "$DistDir\ImageViewer.exe" -Force
    Write-Host "  Copied: ImageViewer.exe" -ForegroundColor Green
} else {
    Write-Host "  WARNING: ImageViewer.exe not found (run build.ps1 first)" -ForegroundColor Yellow
}

# Emulator
if (Test-Path $EmuExe) {
    Copy-Item $EmuExe "$DistDir\tikiemul.exe" -Force
    Write-Host "  Copied: tikiemul.exe" -ForegroundColor Green
} else {
    Write-Host "  WARNING: tikiemul.exe not found" -ForegroundColor Yellow
}

# ROM
$romFile = "$ProjectRoot\tiki.rom"
if (Test-Path $romFile) {
    Copy-Item $romFile "$DistDir\tiki.rom" -Force
    Write-Host "  Copied: tiki.rom" -ForegroundColor Green
} else {
    Write-Host "  WARNING: tiki.rom not found" -ForegroundColor Yellow
}

# Base disk
if (Test-Path $BaseDisk) {
    Copy-Item $BaseDisk "$DistDir\workbase.dsk" -Force
    Write-Host "  Copied: workbase.dsk" -ForegroundColor Green
} else {
    Write-Host "  WARNING: workbase.dsk not found" -ForegroundColor Yellow
}

# slides.com
if (Test-Path $comFile) {
    Copy-Item $comFile "$DistDir\slides.com" -Force
    Write-Host "  Copied: slides.com" -ForegroundColor Green
}

# Step 4: Launch emulator
if (-not $NoLaunch) {
    if (-not (Test-Path $EmuExe)) {
        Write-Host "WARNING: Emulator not found at $EmuExe" -ForegroundColor Yellow
        Write-Host "You can launch it manually with: $EmuExe -diskb `"$WorkDisk`"" -ForegroundColor Yellow
    } else {
        Write-Host ""
        Write-Host "Starting emulator..." -ForegroundColor Cyan
        Write-Host "  A: $WorkDisk" -ForegroundColor DarkGray
        Write-Host ""
        Write-Host "  After boot: $comName" -ForegroundColor Yellow
        Write-Host ""
        
        Start-Process $EmuExe -ArgumentList "-diska `"$WorkDisk`""
    }
}

Write-Host "Done!" -ForegroundColor Green
