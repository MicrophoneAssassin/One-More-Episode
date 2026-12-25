using System.Buffers.Binary;
using System.Text;
using OneMoreEpisode.Core;

namespace OneMoreEpisode.Core.Tests;

public class SubtitlesTests
{
    // Just enough of each format: an id, a size and a body, or a size, a name and a body.
    private static byte[] Element(string id, params byte[][] body)
    {
        var all = body.SelectMany(b => b).ToArray();
        return [.. Convert.FromHexString(id), 0x40, (byte)all.Length, .. all]; // bodies under 256 bytes
    }

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    private static byte[] MkvTrack(byte type, string? language, string name = "", byte forced = 0, string? tag = null) => Element("AE",
        Element("83", [type]), Element("55AA", [forced]), Element("536E", Text(name)),
        language is null ? [] : Element("22B59C", Text(language)), tag is null ? [] : Element("22B59D", Text(tag)));

    private static byte[] Mkv(params byte[][] parts) =>
        [.. Element("1A45DFA3", Element("4282", Text("matroska"))), .. Convert.FromHexString("18538067"), 0x01, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, .. parts.SelectMany(p => p)];

    private static byte[] Box(string name, params byte[][] body)
    {
        var all = body.SelectMany(b => b).ToArray();
        var size = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(size, all.Length + 8);
        return [.. size, .. Text(name), .. all];
    }

    private static byte[] Mp4Track(byte id, string kind, string language, params byte[][] more)
    {
        var packed = (language[0] - 0x60) << 10 | (language[1] - 0x60) << 5 | (language[2] - 0x60);
        return Box("trak", Box("tkhd", new byte[15], [id], new byte[60]), Box("mdia",
            Box("mdhd", new byte[20], [(byte)(packed >> 8), (byte)packed, 0, 0]), Box("hdlr", new byte[8], Text(kind), new byte[13])), more.SelectMany(b => b).ToArray());
    }

    private static Subtitles Read(string name, byte[] video, params string[] beside)
    {
        using var temp = new TempFolder();
        foreach (var file in beside)
        {
            var path = Path.Combine(temp.Path, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
        File.WriteAllBytes(Path.Combine(temp.Path, name), video);
        return Subtitles.For(Path.Combine(temp.Path, name));
    }

    [Fact]
    public void ReadsTracksInAnMkv()
    {
        var found = Read("a.mkv", Mkv(Element("1654AE6B",
            MkvTrack(1, "und"), MkvTrack(2, "jpn"), MkvTrack(17, "eng", forced: 1), MkvTrack(17, "eng", "Signs & Songs"),
            MkvTrack(17, "ger"), MkvTrack(17, null), MkvTrack(17, "und"), MkvTrack(17, "por", tag: "pt-BR"))));
        Assert.True(found.IsSure);
        Assert.Equal([new("en", true, 0), new("en", true, 1), new("de", false, 2), new("en", false, 3), new(null, false, 4), new("pt", false, 5)], found.All);
        Assert.Equal("Subtitles: German, English, unlabelled, Portuguese", found.Summary);
    }

    [Fact]
    public void FindsTracksStoredAfterTheVideo()
    {
        var cluster = Element("1F43B675", new byte[50]);
        byte[] SeekHead(byte position) => Element("114D9B74", Element("4DBB", Element("53AB", Convert.FromHexString("1654AE6B")), Element("53AC", [position])));
        var video = Mkv(SeekHead((byte)(SeekHead(0).Length + cluster.Length)), cluster, Element("1654AE6B", MkvTrack(17, "fre")));
        Assert.Equal([new("fr", false, 0)], Read("a.mkv", video).All);
    }

    [Fact]
    public void ReadsTracksInAnMp4ButNotChapters()
    {
        var found = Read("a.mp4", [.. Box("ftyp", Text("isom")), .. Box("mdat", new byte[99]), .. Box("moov",
            Mp4Track(1, "vide", "und", Box("tref", Box("chap", [0, 0, 0, 2]))), Mp4Track(2, "text", "eng"), Mp4Track(3, "sbtl", "spa"), Mp4Track(4, "sbtl", "und"))]);
        Assert.True(found.IsSure);
        Assert.Equal([new("es", false, 0), new(null, false, 1)], found.All);
    }

    [Fact]
    public void SaysWhenItCantTell()
    {
        foreach (var name in (string[])["a.avi", "a.mkv", "a.mp4"])
            foreach (var video in (byte[][])[[], [0, 0, 0, 0, 0, 0, 0, 0, 0], [0x1A, 0x45, 0xDF, 0xA3, 0xFF], Text("not a video at all")])
                Assert.Equal((0, false), (Read(name, video).All.Count, Read(name, video).IsSure));
        Assert.False(Subtitles.For(@"C:\nowhere\a.mkv").IsSure);
        Assert.Equal("Can't tell if this has subtitles", Read("a.avi", []).Summary);
        Assert.Equal("No subtitles found", Read("a.mkv", Mkv(Element("1654AE6B", MkvTrack(1, "und")))).Summary);
    }

    [Fact]
    public void FindsFilesBesideTheVideo()
    {
        var found = Read("Rocky.avi", [], "Rocky.srt", "Rocky.en.sdh.srt", "ROCKY.English.forced.srt", @"Subs\Rocky.fre.ass", "Rocky 2.srt", "Rocky 2.mkv", "Rockyish.srt", "Other.srt", "Rocky.txt", "Rocky.es.idx", "Rocky.es.sub");
        Assert.All(found.All, s => Assert.StartsWith("Rocky.", Path.GetFileName(s.File), StringComparison.OrdinalIgnoreCase));
        Assert.EndsWith(".idx", found.All.Single(s => s.Language == "es").File);
        Assert.Equal([new("en", false, null), new("en", true, null), new("es", false, null), new("fr", false, null), new(null, false, null)],
            found.All.Select(s => s with { File = null }).OrderBy(s => s.Language ?? "z").ThenBy(s => s.IsPartial));
    }

    [Fact]
    public void PicksFullSubtitlesInTheLanguage()
    {
        string[] Arguments(string? language, params Subtitle[] all) => VlcPlayer.SubtitleArguments(new(all, true), language);
        Subtitle forced = new("en", true, 0), spanish = new("es", false, 1), english = new("en", false, 2), unlabelled = new(null, false, 3);

        Assert.Empty(Arguments(null, english));
        Assert.Equal(["--sub-language=en", "--sub-track=2"], Arguments("en", forced, spanish, english, unlabelled));
        Assert.Equal(["--sub-language=en", "--sub-track=3"], Arguments("en", spanish, unlabelled));
        Assert.Equal(["--sub-language=en"], Arguments("en", forced, spanish));
        Assert.Equal("Subtitles for foreign lines only: English", new Subtitles([forced], true).Summary);
    }

    [Fact]
    public void PrefersAFileSomeoneAdded()
    {
        Subtitle inside = new("en", false, 0), other = new("es", false, 1), plain = new(null, false, null, @"D:\a.srt"),
            english = new("en", false, null, @"D:\a.eng.srt"), french = new("fr", false, null, @"D:\a.fr.srt"), forced = new("en", true, null, @"D:\a.en.forced.srt");
        string[] Arguments(bool isSure, params Subtitle[] all) => VlcPlayer.SubtitleArguments(new(all, isSure), "en");

        Assert.Equal(["--sub-language=en", "--no-sub-autodetect-file", @"--sub-file=D:\a.srt", "--sub-track=2"], Arguments(true, inside, other, french, plain));
        Assert.Contains(@"--sub-file=D:\a.eng.srt", Arguments(true, inside, plain, english));
        Assert.Equal(["--sub-language=en", "--sub-track=0"], Arguments(true, inside, french, forced));
        // The place isn't known if the video couldn't be looked into.
        Assert.Equal(["--sub-language=en", "--no-sub-autodetect-file", @"--sub-file=D:\a.srt"], Arguments(false, plain));
    }

    [Theory]
    [InlineData("eng", "en")]
    [InlineData("English", "en")]
    [InlineData("deu", "de")]
    [InlineData("nob", "no")]
    [InlineData("zh-Hans", "zh")]
    [InlineData("und", null)]
    [InlineData("sdh", null)]
    [InlineData("", null)]
    public void KnowsLanguages(string text, string? code) => Assert.Equal(code, Language.CodeFor(text));

    [Fact]
    public void EveryLanguageOfferedHasAName() =>
        Assert.All(Language.Common, language => Assert.Equal((language.Code, true), (Language.CodeFor(language.Name), language.Name.Length > 2)));

    [Fact]
    public void LanguageComesBackAfterSaving()
    {
        using var temp = new TempFolder();
        var saved = new SavedFiles(temp.Path);
        Assert.Null(saved.SubtitleLanguage);
        saved.SubtitleLanguage = "en";
        saved.Theme = "Arcade";
        Assert.Equal("en", new SavedFiles(temp.Path).SubtitleLanguage);
    }
}
