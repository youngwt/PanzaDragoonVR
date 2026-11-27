using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace PdzDecoding.Tests;

/// <summary>One frame of a synthetic reticle: its pixels' and colour table's offsets in <c>COMMON.CGB</c>, its height (all are 24 wide) and CMDPMOD.</summary>
internal readonly record struct TestFrame(int Pixels, int Table, int Height, ushort Pmod = SyntheticReticle.Mode1);

/// <summary>
/// Builds the reticle's part of <c>1ST_READ.PRG</c> and a <c>COMMON.CGB</c> in the spike's format: four 24-pixel
/// colour mode 1 sprites with their colour tables, and a frame list of 28-byte records, the four frames then the same
/// four in reverse. Every byte is made here; nothing comes from the disc.
/// </summary>
internal static class SyntheticReticle
{
    /// <summary>CMDPMOD of a frame: colour mode 1, index 0 transparent, Gouraud shading, as the spike found.</summary>
    public const ushort Mode1 = 0x148C;

    /// <summary>CMDCTRL of a frame: a scaled sprite.</summary>
    public const ushort ScaledSprite = 0x1001;

    /// <summary>The bytes of <see cref="Cgb"/>.</summary>
    public const int CgbSize = 0x480;

    /// <summary>The four frames of <see cref="Cgb"/>: heights 22, 17, 22 and 24, frames 0 and 1 sharing a colour table.</summary>
    public static readonly TestFrame[] Frames =
    {
        new(0x000, 0x420, 22), new(0x110, 0x420, 17), new(0x1E0, 0x460, 22), new(0x2F0, 0x440, 24),
    };

    /// <summary>Colour table <paramref name="table"/>'s entry <paramref name="i"/>: RGB555, red i, green 31 - i, blue the table's number.</summary>
    public static ushort TableColour(int table, int i) => (ushort)(i | ((31 - i) << 5) | ((table + 1) << 10));

    /// <summary>The 4-bit pixel at (<paramref name="x"/>, <paramref name="y"/>) of frame <paramref name="frame"/>: (x + y + frame) mod 16.</summary>
    public static int Pixel(int frame, int x, int y) => (x + y + frame) % 16;

    /// <summary>
    /// A <c>COMMON.CGB</c> of <see cref="CgbSize"/> bytes: the pixels of each of <see cref="Frames"/> at its offset, high
    /// nibble first, and three colour tables of <see cref="TableColour"/> at 0x420, 0x440 and 0x460.
    /// </summary>
    public static byte[] Cgb()
    {
        var cgb = new byte[CgbSize];
        for (int f = 0; f < Frames.Length; f++)
        {
            for (int y = 0; y < Frames[f].Height; y++)
            {
                for (int x = 0; x < 24; x += 2)
                {
                    cgb[Frames[f].Pixels + (y * 24 + x) / 2] = (byte)((Pixel(f, x, y) << 4) | Pixel(f, x + 1, y));
                }
            }
        }

        for (int t = 0; t < 3; t++)
        {
            for (int i = 0; i < 16; i++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(cgb.AsSpan(0x420 + t * 0x20 + i * 2), TableColour(t, i));
            }
        }

        return cgb;
    }

    /// <summary>
    /// A frame list of <paramref name="frames"/> in order then in reverse (or as given when <paramref name="mirror"/> is
    /// false), its last record's flag word ending it.
    /// </summary>
    public static byte[] List(IReadOnlyList<TestFrame>? frames = null, bool mirror = true)
    {
        frames ??= Frames;
        TestFrame[] records = mirror ? frames.Concat(frames.Reverse()).ToArray() : frames.ToArray();
        var list = new byte[records.Length * Reticle.RecordSize];
        for (int i = 0; i < records.Length; i++)
        {
            Span<byte> at = list.AsSpan(i * Reticle.RecordSize);
            TestFrame f = records[i];
            BinaryPrimitives.WriteUInt16BigEndian(at, (ushort)(i == records.Length - 1 ? 0x0101 : 0x0001));
            BinaryPrimitives.WriteUInt16BigEndian(at[2..], ScaledSprite);
            BinaryPrimitives.WriteUInt16BigEndian(at[4..], f.Pmod);
            BinaryPrimitives.WriteUInt16BigEndian(at[6..], (ushort)(Reticle.SpriteBase + f.Pixels / 8));
            BinaryPrimitives.WriteUInt16BigEndian(at[8..], (ushort)((3 << 8) | f.Height));
            BinaryPrimitives.WriteUInt16BigEndian(at[10..], (ushort)(Reticle.SpriteBase + f.Table / 8));
            BinaryPrimitives.WriteInt32BigEndian(at[12..], 24 << 12);
            BinaryPrimitives.WriteInt32BigEndian(at[16..], f.Height << 12);
            BinaryPrimitives.WriteInt32BigEndian(at[20..], -10 << 12);
            BinaryPrimitives.WriteInt32BigEndian(at[24..], f.Height / 2 << 12);
        }

        return list;
    }

    /// <summary>
    /// <paramref name="head"/> (a <c>1ST_READ</c> of its own, or nothing), then 0x40 bytes of 0xEE, then each of
    /// <paramref name="lists"/> with 0x20 bytes of 0xEE after it. Returns the bytes and each list's file offset.
    /// </summary>
    public static (byte[] FirstRead, int[] Lists) FirstRead(byte[]? head, params byte[][] lists)
    {
        var data = new List<byte>(head ?? Array.Empty<byte>());
        // Keep the lists at even offsets, where records are looked for.
        if (data.Count % 2 == 1)
        {
            data.Add(0xEE);
        }

        data.AddRange(Enumerable.Repeat((byte)0xEE, 0x40));
        var offsets = new int[lists.Length];
        for (int i = 0; i < lists.Length; i++)
        {
            offsets[i] = data.Count;
            data.AddRange(lists[i]);
            data.AddRange(Enumerable.Repeat((byte)0xEE, 0x20));
        }

        return (data.ToArray(), offsets);
    }

    /// <summary><paramref name="head"/> with the reticle's frame list after it, as <see cref="FirstRead"/> places it.</summary>
    public static byte[] WithList(byte[] head) => FirstRead(head, List()).FirstRead;

    /// <summary>
    /// Frame <paramref name="frame"/> of <see cref="Cgb"/> as 8-bit RGBA worked out here, not by the library's decoder:
    /// each pixel its table's colour, each channel <c>c * 255 / 31</c>, index 0 transparent.
    /// </summary>
    public static byte[] Rgba(int frame)
    {
        TestFrame f = Frames[frame];
        int table = (f.Table - 0x420) / 0x20;
        var rgba = new byte[24 * f.Height * 4];
        for (int y = 0; y < f.Height; y++)
        {
            for (int x = 0; x < 24; x++)
            {
                int index = Pixel(frame, x, y);
                ushort colour = TableColour(table, index);
                int p = (y * 24 + x) * 4;
                rgba[p] = (byte)((colour & 31) * 255 / 31);
                rgba[p + 1] = (byte)(((colour >> 5) & 31) * 255 / 31);
                rgba[p + 2] = (byte)(((colour >> 10) & 31) * 255 / 31);
                rgba[p + 3] = (byte)(index == 0 ? 0 : 255);
            }
        }

        return rgba;
    }
}
