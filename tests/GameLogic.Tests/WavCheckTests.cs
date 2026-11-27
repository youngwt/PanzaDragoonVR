using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace PanzaDragoonVR.Logic.Tests;

/// <summary>
/// The contract's WAV subset for the <c>sound</c> kind, as the game checks it, and a sound looked up
/// through the manifest. The same checks as <c>wav_problem</c> in <c>tools/manifest.py</c>;
/// the shared cases in <c>tests/fixtures/asset-rules/</c> hold the two together.
/// </summary>
public sealed class WavCheckTests : IDisposable
{
    private const string GunShot = "rider.gun_shot";
    private const string GunShotPath = "sounds/rider.gun_shot.wav";

    private readonly string _folder;

    public WavCheckTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "pdz-wav-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static byte[] Chunk(string tag, byte[] body)
    {
        byte[] head = new byte[8];
        Encoding.ASCII.GetBytes(tag).CopyTo(head, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(4), (uint)body.Length);
        return head.Concat(body).Concat(new byte[body.Length & 1]).ToArray();
    }

    private static byte[] Fmt(int format = 1, int channels = 1, int rate = 44100, int bits = 16)
    {
        byte[] fmt = new byte[16];
        int align = channels * bits / 8;
        BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(0), (ushort)format);
        BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(2), (ushort)channels);
        BinaryPrimitives.WriteUInt32LittleEndian(fmt.AsSpan(4), (uint)rate);
        BinaryPrimitives.WriteUInt32LittleEndian(fmt.AsSpan(8), (uint)(rate * align));
        BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(12), (ushort)align);
        BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(14), (ushort)bits);
        return fmt;
    }

    private static byte[] Riff(params byte[][] chunks)
    {
        byte[] body = Encoding.ASCII.GetBytes("WAVE").Concat(chunks.SelectMany(c => c)).ToArray();
        byte[] head = new byte[8];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(head, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(4), (uint)body.Length);
        return head.Concat(body).ToArray();
    }

    private static byte[] Wav(int format = 1, int channels = 1, int rate = 44100, int bits = 16) =>
        Riff(Chunk("fmt ", Fmt(format, channels, rate, bits)), Chunk("data", new byte[8]));

    public static IEnumerable<object[]> Subset() =>
        from channels in new[] { 1, 2 }
        from bits in new[] { 8, 16 }
        from rate in new[] { 8000, 22050, 44100, 48000 }
        select new object[] { channels, bits, rate };

    [Theory]
    [MemberData(nameof(Subset))]
    public void WavProblem_TheSubset_IsUsable(int channels, int bits, int rate)
    {
        Assert.Null(AssetManifest.WavProblem(Wav(channels: channels, bits: bits, rate: rate)));
    }

    [Fact]
    public void WavProblem_OtherChunks_ArePassedOver()
    {
        byte[] fmt = Fmt().Concat(new byte[2]).ToArray();
        byte[] wav = Riff(Chunk("LIST", Encoding.ASCII.GetBytes("odd")), Chunk("fmt ", fmt), Chunk("fact", new byte[4]), Chunk("data", new byte[4]));

        Assert.Null(AssetManifest.WavProblem(wav));
    }

    [Theory]
    [InlineData("")]
    [InlineData("RIFF")]
    [InlineData("RIFF\u0004\0\0\0AVI ")]
    [InlineData("OggS, not a WAV at all, padded out")]
    public void WavProblem_NotRiffWave_IsNotAWav(string text)
    {
        Assert.Equal("not a WAV file", AssetManifest.WavProblem(Encoding.Latin1.GetBytes(text)));
    }

    [Theory]
    [InlineData(3, 1, 44100, 32, "a WAV of format 3; it must be uncompressed PCM (format 1)")]
    [InlineData(0xFFFE, 1, 44100, 16, "a WAV of format 65534; it must be uncompressed PCM (format 1)")]
    [InlineData(1, 6, 44100, 16, "a WAV of 6 channels; it must be mono or stereo")]
    [InlineData(1, 0, 44100, 16, "a WAV of 0 channels; it must be mono or stereo")]
    [InlineData(1, 1, 44100, 24, "a 24-bit WAV; it must be 8 or 16 bits")]
    [InlineData(1, 1, 96000, 16, "a WAV of 96000 Hz; it must be 8000 to 48000 Hz")]
    [InlineData(1, 1, 7999, 16, "a WAV of 7999 Hz; it must be 8000 to 48000 Hz")]
    public void WavProblem_OutsideTheSubset_SaysWhy(int format, int channels, int rate, int bits, string reason)
    {
        Assert.Equal(reason, AssetManifest.WavProblem(Wav(format, channels, rate, bits)));
    }

    [Fact]
    public void WavProblem_ChunksMissingOrBroken_SaysWhich()
    {
        Assert.Equal("it has no data chunk", AssetManifest.WavProblem(Riff(Chunk("fmt ", Fmt()))));
        Assert.Equal("it has no fmt chunk", AssetManifest.WavProblem(Riff(Chunk("data", new byte[2]))));
        Assert.Equal("its fmt chunk is shorter than 16 bytes",
            AssetManifest.WavProblem(Riff(Chunk("fmt ", Fmt()[..14]), Chunk("data", Array.Empty<byte>()))));
        Assert.Equal("a chunk runs past the end of the file", AssetManifest.WavProblem(Wav()[..^1]));
    }

    [Fact]
    public void WavProblem_AChunkOfTheLargestSize_RunsPastTheEnd()
    {
        byte[] wav = Wav();
        BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(16), uint.MaxValue);

        Assert.Equal("a chunk runs past the end of the file", AssetManifest.WavProblem(wav));
    }

    private AssetLookup FindSound(byte[] contents, string kind = AssetManifest.SoundKind, string wanted = AssetManifest.SoundKind)
    {
        string full = Path.Combine(_folder, GunShotPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, contents);
        string json = $$"""
            {"format": 1, "generator": "test", "source": null, "assets": [
              {"id": "{{GunShot}}", "kind": "{{kind}}", "path": "{{GunShotPath}}", "bytes": {{contents.Length}}}]}
            """;
        File.WriteAllText(Path.Combine(_folder, AssetManifest.FileName), json);
        return AssetManifest.Load(_folder).Find(GunShot, wanted);
    }

    [Fact]
    public void Find_AWavInTheSubset_IsFound()
    {
        AssetLookup lookup = FindSound(Wav());

        Assert.Equal(AssetLookupStatus.Found, lookup.Status);
        Assert.Equal(Path.Combine(_folder, GunShotPath), lookup.FullPath);
    }

    [Fact]
    public void Find_AWavOutsideTheSubset_IsAnUnreadableSound()
    {
        AssetLookup lookup = FindSound(Wav(bits: 24));

        Assert.Equal(AssetLookupStatus.Problem, lookup.Status);
        Assert.Equal($"{GunShot}: {GunShotPath}: unreadable sound: a 24-bit WAV; it must be 8 or 16 bits", lookup.Problem);
    }

    [Fact]
    public void Find_ASoundListedAsAnImage_IsTheWrongKind()
    {
        AssetLookup lookup = FindSound(Wav(), kind: AssetManifest.ImageKind);

        Assert.Equal(AssetLookupStatus.Problem, lookup.Status);
        Assert.Equal($"{GunShot}: wrong kind: the manifest says 'image', the game needs 'sound'", lookup.Problem);
    }
}
