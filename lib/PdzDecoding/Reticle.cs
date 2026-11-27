using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;

namespace PdzDecoding;

/// <summary>
/// One record of a sprite frame list in <c>1ST_READ</c>, 28 bytes, big-endian: a flag word (<see cref="Reticle.ListEnd"/>
/// ends the list), then CMDCTRL, CMDPMOD, CMDSRCA, CMDSIZE and CMDCOLR (in that order, not VDP1's), then four 20.12
/// longs: width, height, x offset and y offset. CMDSRCA and CMDCOLR are VRAM addresses / 8.
/// </summary>
public readonly record struct FrameRecord(int Offset, ushort Flags, ushort Ctrl, ushort Pmod, ushort Srca, ushort Size, ushort Colr)
{
    /// <summary>The record as a texture record, for the mode 1 decoder.</summary>
    public TextureRecord Texture => new(Offset, Pmod, Colr, Srca, Size);

    /// <summary>The five command words, which together say which sprite this is.</summary>
    public (ushort, ushort, ushort, ushort, ushort) Words => (Ctrl, Pmod, Srca, Size, Colr);
}

/// <summary>Where the reticle came from: the file offset in <c>1ST_READ</c> of its frame list.</summary>
public sealed record ReticleSources(int FrameList)
{
    /// <summary>One line, with no full stop: <c>reticle from the frame list at 0x58C9C of 1ST_READ.PRG</c>.</summary>
    public string Describe() => string.Create(CultureInfo.InvariantCulture,
        $"reticle from the frame list at 0x{FrameList:X} of {Reticle.ListFile}");
}

/// <summary>The reticle's four frames ready to write, in frame order, and where they came from.</summary>
public sealed record ReticleImages(ReticleSources Sources, IReadOnlyList<(ExtractedFile File, byte[] Png)> Files);

/// <summary>
/// The aiming reticle, as <c>zwei-disc-formats.md</c>, "Reticle and lock-on marker", says and
/// <c>tools/sprite_probe.py</c> does: four colour mode 1 sprites in <c>COMMON.CGB</c>, with their colour tables in the
/// same file, listed in a frame list in <c>1ST_READ.PRG</c> of eight records, the four frames and then the same four in
/// reverse. The list is found by its shape, not by an offset for each disc, and the frames are decoded by
/// <see cref="Textures.DecodeMode1"/>'s rules (index 0 transparent) and written by <see cref="PngWriter"/>.
/// </summary>
public static class Reticle
{
    /// <summary>The disc file holding the frame list.</summary>
    public const string ListFile = "1ST_READ.PRG";

    /// <summary>The disc file holding the frames' pixels and colour tables.</summary>
    public const string SpriteFile = "COMMON.CGB";

    /// <summary>
    /// Where <see cref="SpriteFile"/> sits in VDP1 VRAM, as VRAM address / 8, the unit of CMDSRCA and CMDCOLR: VRAM
    /// 0x10000, as the save state shows it. The file does not hold it.
    /// </summary>
    public const int SpriteBase = 0x10000 / 8;

    /// <summary>The bytes of one frame record.</summary>
    public const int RecordSize = 28;

    /// <summary>The flag word's bit that ends a list.</summary>
    public const ushort ListEnd = 0x0100;

    /// <summary>The frames the reticle has: the first four records of its list.</summary>
    public const int Frames = 4;

    /// <summary>The asset ID of frame <paramref name="frame"/>, from 0: <c>hud.reticle_0</c>.</summary>
    public static string FrameId(int frame) => string.Create(CultureInfo.InvariantCulture, $"hud.reticle_{frame}");

    /// <summary>Where frame <paramref name="frame"/> goes in the asset folder: <c>images/hud/reticle_0.png</c>.</summary>
    public static string FramePath(int frame) => string.Create(CultureInfo.InvariantCulture, $"{Folder}/reticle_{frame}.png");

    /// <summary>The folder inside the output folder that the frames go in.</summary>
    public const string Folder = "images/hud";

    /// <summary>
    /// The reticle's four frames as PNGs, or null and a one-line notice, with no full stop, saying why there are none:
    /// either file missing, no frame list or more than one, or a frame outside <see cref="SpriteFile"/> or not in colour
    /// mode 1. It is all four or none, and nothing here stops the rest of extraction.
    /// </summary>
    public static (ReticleImages? Images, string? Notice) FromDisc(DiscImage disc)
    {
        try
        {
            if (disc.Find(ListFile) is not DiscFile list)
            {
                return (null, $"the disc has no {ListFile}");
            }

            if (disc.Find(SpriteFile) is not DiscFile sprites)
            {
                return (null, $"the disc has no {SpriteFile}");
            }

            return (FromFiles(disc.ReadFile(list), disc.ReadFile(sprites)), null);
        }
        catch (DecodingException e)
        {
            return (null, e.Message);
        }
    }

    /// <summary>The four frames from the bytes of <see cref="ListFile"/> and <see cref="SpriteFile"/>.</summary>
    /// <exception cref="DecodingException">No frame list, more than one, or a frame that cannot be decoded.</exception>
    public static ReticleImages FromFiles(byte[] firstRead, byte[] cgb)
    {
        int at = FindList(firstRead);
        var files = new List<(ExtractedFile, byte[])>();
        for (int frame = 0; frame < Frames; frame++)
        {
            FrameRecord record = Read(firstRead, at + frame * RecordSize);
            TextureRecord texture = record.Texture;
            string where = string.Create(CultureInfo.InvariantCulture, $"frame {frame} (the record at 0x{record.Offset:X} of {ListFile})");
            if (texture.ColourMode != 1)
            {
                throw new DecodingException(string.Create(CultureInfo.InvariantCulture,
                    $"{where} is colour mode {texture.ColourMode} (CMDPMOD 0x{texture.Pmod:X4}), not 1"));
            }

            if (!Textures.Fits(texture, SpriteBase, cgb.Length))
            {
                throw new DecodingException($"{where} lies outside {SpriteFile}");
            }

            byte[] rgba = Textures.DecodeMode1(cgb, SpriteBase, texture);
            files.Add((new ExtractedFile(FrameId(frame), FramePath(frame), texture.Width, texture.Height),
                PngWriter.Encode(texture.Width, texture.Height, rgba)));
        }

        return new ReticleImages(new ReticleSources(at), files);
    }

    /// <summary>
    /// The file offset of the reticle's frame list in <paramref name="firstRead"/>: the one list of
    /// 2 * <see cref="Frames"/> records whose second half is its first in reverse (see <see cref="FindLists"/>).
    /// </summary>
    /// <exception cref="DecodingException">No such list, or more than one.</exception>
    public static int FindList(byte[] firstRead)
    {
        var found = new List<int>();
        foreach (List<FrameRecord> list in FindLists(firstRead))
        {
            if (list.Count != 2 * Frames)
            {
                continue;
            }

            bool mirrored = true;
            for (int i = 0; i < Frames; i++)
            {
                mirrored &= list[i].Words == list[2 * Frames - 1 - i].Words;
            }

            if (mirrored)
            {
                found.Add(list[0].Offset);
            }
        }

        return found.Count switch
        {
            1 => found[0],
            0 => throw new DecodingException(string.Create(CultureInfo.InvariantCulture,
                $"{ListFile} holds no reticle frame list ({2 * Frames} frame records, {Frames} frames then the same in reverse)")),
            _ => throw new DecodingException(string.Create(CultureInfo.InvariantCulture,
                $"{ListFile} holds {found.Count} reticle frame lists, not one")),
        };
    }

    /// <summary>
    /// Every sprite frame list in <paramref name="firstRead"/>, as <c>tools/sprite_probe.py</c>'s
    /// <c>find_frame_lists</c> finds them: runs of records at even offsets whose flag word, but for
    /// <see cref="ListEnd"/>, is 0 or 1, whose CMDSIZE gives a width and height that are not 0, and whose 20.12 width
    /// and height equal CMDSIZE's; each list ends with the record whose flag word has <see cref="ListEnd"/>.
    /// </summary>
    public static List<List<FrameRecord>> FindLists(byte[] firstRead)
    {
        var lists = new List<List<FrameRecord>>();
        var current = new List<FrameRecord>();
        int offset = 0;
        while (offset + RecordSize <= firstRead.Length)
        {
            FrameRecord record = Read(firstRead, offset);
            ReadOnlySpan<byte> bytes = firstRead.AsSpan(offset);
            int width = (record.Size >> 8) * 8;
            int height = record.Size & 0xFF;
            if (width != 0 && height != 0
                && BinaryPrimitives.ReadInt32BigEndian(bytes[12..]) == width << 12
                && BinaryPrimitives.ReadInt32BigEndian(bytes[16..]) == height << 12
                && (record.Flags & ~ListEnd) is 0 or 1)
            {
                current.Add(record);
                offset += RecordSize;
                if ((record.Flags & ListEnd) != 0)
                {
                    lists.Add(current);
                    current = new List<FrameRecord>();
                }

                continue;
            }

            current = new List<FrameRecord>();
            offset += 2;
        }

        return lists;
    }

    private static FrameRecord Read(byte[] firstRead, int offset)
    {
        ReadOnlySpan<byte> b = firstRead.AsSpan(offset, RecordSize);
        return new FrameRecord(offset,
            BinaryPrimitives.ReadUInt16BigEndian(b),
            BinaryPrimitives.ReadUInt16BigEndian(b[2..]),
            BinaryPrimitives.ReadUInt16BigEndian(b[4..]),
            BinaryPrimitives.ReadUInt16BigEndian(b[6..]),
            BinaryPrimitives.ReadUInt16BigEndian(b[8..]),
            BinaryPrimitives.ReadUInt16BigEndian(b[10..]));
    }
}
