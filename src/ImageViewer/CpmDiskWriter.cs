using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ImageViewer;

/// <summary>
/// Writes files to a TIKI-100 CP/M 2.2 400K disk image.
/// Copies a base disk, clears old deploy entries, and adds new files.
/// </summary>
public class CpmDiskWriter
{
    // TIKI-100 400K disk parameters
    private const int SectorSize = 512;
    private const int SectorsPerTrack = 10;
    private const int Sides = 2;
    private const int Tracks = 40;
    private const int BlockSize = 2048;
    private const int DirEntries = 128;
    private const int ReservedTracks = 1;
    private const int DirEntrySize = 32;
    private const int CpmRecordSize = 128;
    private const byte CpmEmpty = 0xE5;
    private const int ImageSize = 409600;
    private const int Exm = 1; // EXM for 2KB blocks on this format

    private const int DataOffset = ReservedTracks * Sides * SectorsPerTrack * SectorSize;
    private const int DirSize = DirEntries * DirEntrySize;
    private const int DirBlocks = DirSize / BlockSize;
    private const int FirstDataBlock = DirBlocks;
    private const int TotalBlocks = (ImageSize - DataOffset) / BlockSize;
    private const int RecsPerExtent = 16 * (BlockSize / CpmRecordSize); // 256

    private byte[] _disk = null!;
    private bool[] _usedBlocks = null!;

    /// <summary>
    /// Creates a work disk from a base disk image, adding the specified files.
    /// Old SLIDES.COM and SLIDE*.BIN entries are removed before adding new ones.
    /// </summary>
    public void CreateDisk(string baseDiskPath, string outputDiskPath, IEnumerable<DiskFile> files)
    {
        _disk = File.ReadAllBytes(baseDiskPath);
        if (_disk.Length != ImageSize)
            throw new InvalidOperationException($"Base disk is {_disk.Length} bytes, expected {ImageSize}");

        _usedBlocks = new bool[TotalBlocks];

        ScanDirectory();

        foreach (var file in files)
            AddFile(file.Name, file.Extension, file.Data);

        File.WriteAllBytes(outputDiskPath, _disk);
    }

    /// <summary>
    /// Scans the directory, marks blocks used by existing (non-deploy) files,
    /// and clears old SLIDES.COM and SLIDE*.BIN entries.
    /// </summary>
    private void ScanDirectory()
    {
        for (int s = 0; s < DirEntries; s++)
        {
            int off = DataOffset + s * DirEntrySize;
            byte user = _disk[off];
            if (user == CpmEmpty || user > 15) continue;

            bool isSlidesCom = MatchName(off, "SLIDES  ", "COM");
            bool isSlideBin = MatchName(off, "SLIDE???", "BIN");

            if (isSlidesCom || isSlideBin)
            {
                _disk[off] = CpmEmpty; // remove old entry
            }
            else
            {
                // Mark blocks used by other files
                for (int i = 0; i < 16; i++)
                {
                    int blk = _disk[off + 16 + i];
                    if (blk > 0 && blk < TotalBlocks)
                        _usedBlocks[blk] = true;
                }
            }
        }
    }

    private bool MatchName(int off, string namePattern, string extPattern)
    {
        for (int i = 0; i < 8; i++)
        {
            char p = namePattern[i];
            if (p != '?' && _disk[off + 1 + i] != (byte)p)
                return false;
        }
        for (int i = 0; i < 3; i++)
        {
            char p = extPattern[i];
            if (p != '?' && (_disk[off + 9 + i] & 0x7F) != (byte)p)
                return false;
        }
        return true;
    }

    private void AddFile(string name, string extension, byte[] data)
    {
        string paddedName = name.ToUpper().PadRight(8)[..8];
        string paddedExt = extension.ToUpper().PadRight(3)[..3];
        int fileSize = data.Length;
        int blocksNeeded = Math.Max(1, (fileSize + BlockSize - 1) / BlockSize);
        int totalRecords = Math.Max(1, (fileSize + CpmRecordSize - 1) / CpmRecordSize);

        if (blocksNeeded <= 16)
            AddSingleExtentFile(paddedName, paddedExt, data, fileSize, blocksNeeded, totalRecords);
        else
            AddMultiExtentFile(paddedName, paddedExt, data, fileSize, blocksNeeded, totalRecords);
    }

    private void AddSingleExtentFile(string name, string ext, byte[] data,
        int fileSize, int blocksNeeded, int totalRecords)
    {
        int slot = FindFreeDirectorySlot();
        var freeBlocks = FindFreeBlocks(blocksNeeded);

        WriteDirEntry(slot, name, ext, 0, (byte)totalRecords, freeBlocks);
        WriteBlockData(freeBlocks, data, 0, fileSize);
    }

    private void AddMultiExtentFile(string name, string ext, byte[] data,
        int fileSize, int blocksNeeded, int totalRecords)
    {
        int extents = (blocksNeeded + 15) / 16;
        int remainBlocks = blocksNeeded;
        int remainRecords = totalRecords;
        int srcOffset = 0;

        for (int extIdx = 0; extIdx < extents; extIdx++)
        {
            int extBlocks = Math.Min(16, remainBlocks);
            int recsInExtent = Math.Min(RecsPerExtent, remainRecords);

            // RC = records in highest logical extent (mod 128; 0 means 128 = full)
            int extRC = recsInExtent % 128;
            if (extRC == 0 && recsInExtent > 0) extRC = 128;

            // EX: base = ext * (EXM+1), plus low bits for logical extents used
            int logExtUsed = (recsInExtent + 127) / 128;
            int exValue = extIdx * (Exm + 1) + (logExtUsed - 1);

            int slot = FindFreeDirectorySlot();
            var freeBlocks = FindFreeBlocks(extBlocks);

            WriteDirEntry(slot, name, ext, (byte)exValue, (byte)extRC, freeBlocks);
            WriteBlockData(freeBlocks, data, srcOffset, fileSize);

            srcOffset += extBlocks * BlockSize;
            remainBlocks -= extBlocks;
            remainRecords -= recsInExtent;
        }
    }

    private int FindFreeDirectorySlot()
    {
        for (int s = 0; s < DirEntries; s++)
        {
            int off = DataOffset + s * DirEntrySize;
            if (_disk[off] == CpmEmpty)
                return s;
        }
        throw new InvalidOperationException("No free directory slot on disk");
    }

    private List<int> FindFreeBlocks(int count)
    {
        var blocks = new List<int>(count);
        for (int b = FirstDataBlock; b < TotalBlocks; b++)
        {
            if (!_usedBlocks[b])
                blocks.Add(b);
            if (blocks.Count >= count)
                break;
        }
        if (blocks.Count < count)
            throw new InvalidOperationException($"Not enough free blocks (need {count}, found {blocks.Count})");
        return blocks;
    }

    private void WriteDirEntry(int slot, string name, string ext, byte ex, byte rc, List<int> blocks)
    {
        int off = DataOffset + slot * DirEntrySize;
        _disk[off] = 0; // user 0

        byte[] fnBytes = Encoding.ASCII.GetBytes(name);
        byte[] exBytes = Encoding.ASCII.GetBytes(ext);
        for (int i = 0; i < 8; i++) _disk[off + 1 + i] = fnBytes[i];
        for (int i = 0; i < 3; i++) _disk[off + 9 + i] = exBytes[i];

        _disk[off + 12] = ex;  // EX
        _disk[off + 13] = 0;   // S1
        _disk[off + 14] = 0;   // S2
        _disk[off + 15] = rc;  // RC

        for (int i = 0; i < 16; i++)
        {
            if (i < blocks.Count)
            {
                _disk[off + 16 + i] = (byte)blocks[i];
                _usedBlocks[blocks[i]] = true;
            }
            else
            {
                _disk[off + 16 + i] = 0;
            }
        }
    }

    private void WriteBlockData(List<int> blocks, byte[] data, int srcOffset, int fileSize)
    {
        for (int b = 0; b < blocks.Count; b++)
        {
            int blkOff = DataOffset + blocks[b] * BlockSize;
            int srcOff = srcOffset + b * BlockSize;
            int count = Math.Min(BlockSize, fileSize - srcOff);

            if (count > 0)
                Array.Copy(data, srcOff, _disk, blkOff, count);

            // Pad remainder with CP/M EOF
            for (int i = count; i < BlockSize; i++)
                _disk[blkOff + i] = 0x1A;
        }
    }
}

public class DiskFile
{
    public string Name { get; }
    public string Extension { get; }
    public byte[] Data { get; }

    public DiskFile(string name, string extension, byte[] data)
    {
        Name = name;
        Extension = extension;
        Data = data;
    }

    /// <summary>
    /// Creates a DiskFile from a file path, extracting name and extension.
    /// </summary>
    public static DiskFile FromPath(string filePath)
    {
        string name = Path.GetFileNameWithoutExtension(filePath);
        string ext = Path.GetExtension(filePath).TrimStart('.');
        byte[] data = File.ReadAllBytes(filePath);
        return new DiskFile(name, ext, data);
    }
}
