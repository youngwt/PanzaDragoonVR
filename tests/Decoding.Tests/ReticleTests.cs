using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;
using static PdzDecoding.Tests.SyntheticReticle;
using static PdzDecoding.Tests.SyntheticTextures;

namespace PdzDecoding.Tests;

/// <summary>
/// The reticle's four frames, a test or more per row of the story's matrix: both discs (the list at any offset), no
/// list, a file missing, a bad frame (outside <c>COMMON.CGB</c> or not mode 1); then the list's shape and the line.
/// Every <c>1ST_READ.PRG</c> and <c>COMMON.CGB</c> is built here; nothing comes from the disc.
/// </summary>
public sealed class ReticleTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pdz-reticle-" + Guid.NewGuid().ToString("N"));

    public ReticleTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private ExtractionResult Run(SyntheticDisc disc) => Extraction.Run(disc.WriteCue(_folder), Path.Combine(_folder, "out"));

    private string Output(string path) => Path.Combine(_folder, "out", path);

    /// <summary>A disc with one Episode 3 texture file, and <c>1ST_READ.PRG</c> and <c>COMMON.CGB</c> when given.</summary>
    private static SyntheticDisc Disc(byte[]? firstRead, byte[]? cgb)
    {
        var disc = new SyntheticDisc { Product = "GS-9049", Version = "V1.001" }.With("E03B0N0.MDB", Mdb(Record())).With("E03B0N0.CGB", SyntheticTextures.Cgb());
        if (firstRead != null)
        {
            disc.With(Reticle.ListFile, firstRead);
        }

        if (cgb != null)
        {
            disc.With(Reticle.SpriteFile, cgb);
        }

        return disc;
    }

    /// <summary>The reticle's notice is <paramref name="notice"/>, its line says so, and the texture is still written with no reticle.</summary>
    private void AssertNoReticle(ExtractionResult result, string notice)
    {
        Assert.Equal(notice, result.ReticleNotice);
        Assert.Null(result.ReticleSources);
        Assert.Empty(result.ReticleFiles);
        Assert.Equal($"no reticle: {notice}", result.ReticleLine());
        Assert.Contains($"; no reticle: {notice}", result.Details());
        Assert.DoesNotContain('\n', notice);
        Assert.False(notice.EndsWith('.'));
        Assert.Equal("e03.tex.e03b0n0.0000", Assert.Single(result.Files).Id);
        Assert.False(Directory.Exists(Output(Reticle.Folder)));
        Assert.DoesNotContain("hud.", File.ReadAllText(Output(Manifest.FileName)));
    }

    // ------------------------------------------------------------ the matrix: both discs

    [Theory]
    [InlineData(0)]
    [InlineData(0x2001)]
    public void Run_ListAtAnyOffset_WritesTheFourFramesListedAsImages(int lead)
    {
        (byte[] firstRead, int[] lists) = FirstRead(Enumerable.Repeat((byte)0x5A, lead).ToArray(), List());

        ExtractionResult result = Run(Disc(firstRead, SyntheticReticle.Cgb()));

        Assert.Equal(new[] { "hud.reticle_0", "hud.reticle_1", "hud.reticle_2", "hud.reticle_3" }, result.ReticleFiles.Select(f => f.Id));
        Assert.Equal(new[] { "images/hud/reticle_0.png", "images/hud/reticle_1.png", "images/hud/reticle_2.png", "images/hud/reticle_3.png" },
            result.ReticleFiles.Select(f => f.Path));
        Assert.Equal(new[] { (24, 22), (24, 17), (24, 22), (24, 24) }, result.ReticleFiles.Select(f => (f.Width, f.Height)));
        Assert.Equal(lists[0], result.ReticleSources!.FrameList);
        Assert.Null(result.ReticleNotice);
        Assert.Equal(1 + 4, result.AssetCount);
        Assert.False(Directory.Exists(Output(Extraction.StagingFolder)));

        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Output(Manifest.FileName)));
        JsonElement[] hud = manifest.RootElement.GetProperty("assets").EnumerateArray()
            .Where(a => a.GetProperty("id").GetString()!.StartsWith("hud.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(result.ReticleFiles.Select(f => f.Id), hud.Select(a => a.GetProperty("id").GetString()));
        Assert.All(hud, a => Assert.Equal("image", a.GetProperty("kind").GetString()));
        Assert.All(hud, a => Assert.Equal(new FileInfo(Output(a.GetProperty("path").GetString()!)).Length, a.GetProperty("bytes").GetInt64()));
    }

    [Fact]
    public void Run_ReticleOnTheDisc_WritesEachFrameAsItsOwnColoursWithIndexZeroTransparent()
    {
        ExtractionResult result = Run(Disc(WithList(Array.Empty<byte>()), SyntheticReticle.Cgb()));

        for (int frame = 0; frame < Reticle.Frames; frame++)
        {
            ExtractedFile file = result.ReticleFiles[frame];
            Assert.Equal(PngWriter.Encode(file.Width, file.Height, Rgba(frame)), File.ReadAllBytes(Output(file.Path)));
        }
    }

    [Fact]
    public void Run_TheSameDiscAsCueAndIso_WritesTheSameFrames()
    {
        SyntheticDisc disc = Disc(WithList(new byte[0x80]), SyntheticReticle.Cgb());
        Extraction.Run(disc.WriteCue(_folder), Path.Combine(_folder, "cue"));
        Extraction.Run(disc.WriteIso(_folder), Path.Combine(_folder, "iso"));

        for (int frame = 0; frame < Reticle.Frames; frame++)
        {
            string path = Reticle.FramePath(frame);
            Assert.Equal(File.ReadAllBytes(Path.Combine(_folder, "cue", path)), File.ReadAllBytes(Path.Combine(_folder, "iso", path)));
        }
    }

    [Fact]
    public void Run_Reticle_NamesItsListInTheLine()
    {
        (byte[] firstRead, int[] lists) = FirstRead(null, List());

        ExtractionResult result = Run(Disc(firstRead, SyntheticReticle.Cgb()));

        Assert.Equal($"reticle from the frame list at 0x{lists[0]:X} of 1ST_READ.PRG", result.ReticleLine());
        Assert.Contains($"; reticle from the frame list at 0x{lists[0]:X} of 1ST_READ.PRG", result.Details());
    }

    // ------------------------------------------------------------ the matrix: no reticle

    [Fact]
    public void Run_NoFirstRead_NoReticleAndTheRestWritten()
    {
        AssertNoReticle(Run(Disc(null, SyntheticReticle.Cgb())), "the disc has no 1ST_READ.PRG");
    }

    [Fact]
    public void Run_NoCommonCgb_NoReticleAndTheRestWritten()
    {
        AssertNoReticle(Run(Disc(WithList(Array.Empty<byte>()), null)), "the disc has no COMMON.CGB");
    }

    [Fact]
    public void Run_NoList_NoReticleAndTheRestWritten()
    {
        // A list of the four frames that is not mirrored is not the reticle's.
        byte[] firstRead = FirstRead(new byte[0x100], List(mirror: false)).FirstRead;

        AssertNoReticle(Run(Disc(firstRead, SyntheticReticle.Cgb())),
            "1ST_READ.PRG holds no reticle frame list (8 frame records, 4 frames then the same in reverse)");
    }

    [Fact]
    public void Run_TwoLists_NoReticleAndTheRestWritten()
    {
        byte[] firstRead = FirstRead(null, List(), List()).FirstRead;

        AssertNoReticle(Run(Disc(firstRead, SyntheticReticle.Cgb())), "1ST_READ.PRG holds 2 reticle frame lists, not one");
    }

    [Fact]
    public void Run_FrameOutsideCommonCgb_NoReticleAndTheRestWritten()
    {
        TestFrame[] frames = Frames.ToArray();
        frames[1] = frames[1] with { Pixels = CgbSize - 0x40 };
        (byte[] firstRead, int[] lists) = FirstRead(null, List(frames));

        AssertNoReticle(Run(Disc(firstRead, SyntheticReticle.Cgb())),
            $"frame 1 (the record at 0x{lists[0] + Reticle.RecordSize:X} of 1ST_READ.PRG) lies outside COMMON.CGB");
    }

    [Fact]
    public void Run_ColourTableOutsideCommonCgb_NoReticleAndTheRestWritten()
    {
        TestFrame[] frames = Frames.ToArray();
        frames[3] = frames[3] with { Table = CgbSize - 0x10 };
        (byte[] firstRead, int[] lists) = FirstRead(null, List(frames));

        AssertNoReticle(Run(Disc(firstRead, SyntheticReticle.Cgb())),
            $"frame 3 (the record at 0x{lists[0] + 3 * Reticle.RecordSize:X} of 1ST_READ.PRG) lies outside COMMON.CGB");
    }

    [Fact]
    public void Run_FrameNotMode1_NoReticleAndTheRestWritten()
    {
        TestFrame[] frames = Frames.ToArray();
        frames[2] = frames[2] with { Pmod = 0x14A4 };
        (byte[] firstRead, int[] lists) = FirstRead(null, List(frames));

        AssertNoReticle(Run(Disc(firstRead, SyntheticReticle.Cgb())),
            $"frame 2 (the record at 0x{lists[0] + 2 * Reticle.RecordSize:X} of 1ST_READ.PRG) is colour mode 4 (CMDPMOD 0x14A4), not 1");
    }

    // ------------------------------------------------------------ the list's shape

    [Fact]
    public void FindLists_RecordsOfTheShape_AreFoundAsListsEndingAtTheEndFlag()
    {
        (byte[] firstRead, int[] lists) = FirstRead(new byte[6], List(Frames.Take(2).ToArray(), mirror: false), List());

        var found = Reticle.FindLists(firstRead);

        Assert.Equal(new[] { 2, 8 }, found.Select(l => l.Count));
        Assert.Equal(lists, found.Select(l => l[0].Offset));
        Assert.Equal(lists[1], Reticle.FindList(firstRead));
    }

    [Fact]
    public void FindLists_WidthNotAsCmdsizeSays_IsNoRecord()
    {
        byte[] list = List();
        // The first record's 20.12 width one pixel wider than CMDSIZE's 24.
        list[14] = 0x90;
        byte[] firstRead = FirstRead(null, list).FirstRead;

        Assert.Equal(new[] { 7 }, Reticle.FindLists(firstRead).Select(l => l.Count));
        Assert.Throws<DecodingException>(() => Reticle.FindList(firstRead));
    }

    [Fact]
    public void ReticleSources_Describe_NamesTheList()
    {
        Assert.Equal("reticle from the frame list at 0x58C9C of 1ST_READ.PRG", new ReticleSources(0x58C9C).Describe());
    }

    [Fact]
    public void FrameIdAndPath_AreTheContractsNames()
    {
        Assert.Equal("hud.reticle_3", Reticle.FrameId(3));
        Assert.Equal("images/hud/reticle_3.png", Reticle.FramePath(3));
    }
}
