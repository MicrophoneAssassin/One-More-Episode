using System.Globalization;

namespace OneMoreEpisode.Core;

/// <summary>A language subtitles can be in, by its two-letter code where it has one.</summary>
public sealed record Language(string Code, string Name)
{
    /// <summary>What a screen reader says.</summary>
    public override string ToString() => Name;

    /// <summary>Codes videos use that Windows doesn't list, and ones for the same language.</summary>
    private static readonly Dictionary<string, string> Others = new(StringComparer.OrdinalIgnoreCase)
    {
        ["alb"] = "sq", ["arm"] = "hy", ["baq"] = "eu", ["bur"] = "my", ["chi"] = "zh", ["cze"] = "cs", ["dut"] = "nl", ["fre"] = "fr",
        ["geo"] = "ka", ["ger"] = "de", ["gre"] = "el", ["ice"] = "is", ["mac"] = "mk", ["may"] = "ms", ["per"] = "fa", ["rum"] = "ro",
        ["slo"] = "sk", ["wel"] = "cy", ["iw"] = "he", ["nb"] = "no", ["nob"] = "no", ["nn"] = "no", ["nno"] = "no", ["nor"] = "no",
    };

    private static readonly Dictionary<string, string> ByAnyName = AllNames();

    /// <summary>The ones offered in Settings, by name. Any other language is still recognised in a video.</summary>
    public static IReadOnlyList<Language> Common { get; } =
    [
        .. "ar bg zh hr cs da nl en et fi fr de el he hi hu id is it ja ko lv lt ms no fa pl pt ro ru sr sk sl es sv ta te th tr uk ur vi"
            .Split(' ').Select(code => new Language(code, NameOf(code))).OrderBy(language => language.Name, StringComparer.CurrentCulture),
    ];

    public static string NameOf(string code) =>
        ByAnyName.ContainsKey(code) ? CultureInfo.GetCultureInfo(code).EnglishName : code;

    private static Dictionary<string, string> AllNames()
    {
        var names = new Dictionary<string, string>(Others, StringComparer.OrdinalIgnoreCase);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures).Where(c => c.Name.Length is 2 or 3))
        {
            var code = names.GetValueOrDefault(culture.Name, culture.Name);
            foreach (var name in (string[])[culture.Name, culture.ThreeLetterISOLanguageName, culture.EnglishName, culture.NativeName])
                names.TryAdd(name, code);
        }
        // In a file's name these mean subtitles for the deaf, not Southern Kurdish.
        names.Remove("sdh");
        return names;
    }

    /// <summary>The code for "en", "eng", "en-US" or "English". Null if it isn't a language, or says it's unknown.</summary>
    public static string? CodeFor(string text) => ByAnyName.GetValueOrDefault(text.Split('-', '_')[0].Trim());
}
