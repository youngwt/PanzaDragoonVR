#nullable enable
using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text.RegularExpressions;

namespace PanzaDragoonVR.Logic;

// The contract's rules for an asset ID, a path, a PNG's first bytes and a WAV, as tools/manifest.py has them.

public sealed partial class AssetManifest
{
    private static readonly Regex IdRule = new(@"\A[a-z0-9_]+(\.[a-z0-9_]+)*\z", RegexOptions.CultureInvariant);
    private static readonly Regex PathChars = new(@"\A[a-z0-9_.\-/]*\z", RegexOptions.CultureInvariant);
    private static readonly byte[] PngSignature = { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>Why <paramref name="id"/> is not a valid asset ID, or null.</summary>
    public static string? IdProblem(string id) =>
        IdRule.IsMatch(id) ? null : "an ID is lowercase letters, digits and underscores in levels separated by single dots";

    /// <summary>Why <paramref name="path"/> breaks the contract's path rules, or null. The same rules as <c>tools/manifest.py</c>.</summary>
    public static string? PathProblem(string path)
    {
        if (path.Length == 0)
        {
            return "a path must not be empty";
        }

        if (path.Contains('\\'))
        {
            return "a path must use forward slashes, not backslashes";
        }

        if (path.StartsWith('/'))
        {
            return "a path must be relative to the asset folder, with no leading slash";
        }

        string[] parts = path.Split('/');
        if (Array.IndexOf(parts, ".") >= 0 || Array.IndexOf(parts, "..") >= 0)
        {
            return "a path must not contain '.' or '..' parts";
        }

        if (Array.IndexOf(parts, "") >= 0)
        {
            return "a path must not contain empty parts";
        }

        if (!PathChars.IsMatch(path))
        {
            return "a path may hold only lowercase letters, digits, underscores, hyphens and dots";
        }

        return null;
    }

    /// <summary>Why the first bytes of a file are not an 8-bit RGB or RGBA PNG, or null.</summary>
    public static string? PngProblem(ReadOnlySpan<byte> head)
    {
        if (head.Length < 26 || !head[..8].SequenceEqual(PngSignature) || !head[12..16].SequenceEqual("IHDR"u8))
        {
            return "not a PNG file";
        }

        byte depth = head[24];
        byte colour = head[25];
        if (depth != 8 || (colour != 2 && colour != 6))
        {
            string name = colour switch
            {
                0 => "greyscale",
                2 => "RGB",
                3 => "palette",
                4 => "greyscale with alpha",
                6 => "RGBA",
                _ => $"colour type {colour}",
            };
            return $"a {depth}-bit {name} PNG; it must be 8-bit RGB or RGBA";
        }

        return null;
    }

    /// <summary>
    /// Why a file's bytes are not a WAV in the contract's subset, or null: RIFF/WAVE, uncompressed PCM
    /// (format 1), 8 or 16 bits, mono or stereo, 8000 to 48000 Hz, with a <c>data</c> chunk. The same
    /// checks, in the same order and words, as <c>wav_problem</c> in <c>tools/manifest.py</c>.
    /// </summary>
    public static string? WavProblem(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12 || !data[..4].SequenceEqual("RIFF"u8) || !data[8..12].SequenceEqual("WAVE"u8))
        {
            return "not a WAV file";
        }

        ReadOnlySpan<byte> fmt = default;
        bool hasFmt = false;
        bool hasData = false;
        long at = 12;
        while (data.Length - at >= 8)
        {
            ReadOnlySpan<byte> tag = data.Slice((int)at, 4);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice((int)at + 4, 4));
            long body = at + 8;
            if (size > data.Length - body)
            {
                return "a chunk runs past the end of the file";
            }

            if (tag.SequenceEqual("fmt "u8) && !hasFmt)
            {
                fmt = data.Slice((int)body, (int)size);
                hasFmt = true;
            }
            else if (tag.SequenceEqual("data"u8))
            {
                hasData = true;
            }

            at = body + size + (size & 1);
        }

        if (!hasFmt)
        {
            return "it has no fmt chunk";
        }

        if (fmt.Length < 16)
        {
            return "its fmt chunk is shorter than 16 bytes";
        }

        ushort format = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
        ushort channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt[2..]);
        uint rate = BinaryPrimitives.ReadUInt32LittleEndian(fmt[4..]);
        ushort bits = BinaryPrimitives.ReadUInt16LittleEndian(fmt[14..]);
        if (format != 1)
        {
            return $"a WAV of format {format}; it must be uncompressed PCM (format 1)";
        }

        if (channels is not (1 or 2))
        {
            return $"a WAV of {channels} channels; it must be mono or stereo";
        }

        if (bits is not (8 or 16))
        {
            return $"a {bits}-bit WAV; it must be 8 or 16 bits";
        }

        if (rate is < 8000 or > 48000)
        {
            return $"a WAV of {rate} Hz; it must be 8000 to 48000 Hz";
        }

        return hasData ? null : "it has no data chunk";
    }
}
