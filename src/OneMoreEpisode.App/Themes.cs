using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace OneMoreEpisode.App;

/// <summary>A set of colours for the whole window. Theme.xaml decides where each one goes.</summary>
/// <param name="Pop">Second bright colour, for shadows and shapes.</param>
/// <param name="Spark">Third bright colour, for shapes only.</param>
public sealed record Theme(
    string Name, bool IsLight, string Page, string Panel, string Control, string Track, string Hover, string Selected,
    string Text, string QuietText, string Accent, string OnAccent, string Pop, string Spark, string Banner, string OnBanner)
{
    /// <summary>The first is what you get until you pick one.</summary>
    public static readonly IReadOnlyList<Theme> All =
    [
        new("Arcade", false, "#170B2E", "#23123F", "#3A2163", "#5B3E8C", "#2E1953", "#4A2A80", "#FBF4FF", "#C3B0E0", "#FF5CAB", "#2A0016", "#1FE0D0", "#FFE14A", "#5A1FA8", "#FFFFFF"),
        new("Paper Cup", true, "#EAF7F7", "#FFFFFF", "#CDEBEC", "#A9CDD1", "#E3F5F5", "#BFE6E8", "#1E1640", "#55507A", "#6B2FA0", "#FFFFFF", "#4FDDE0", "#FF7DB4", "#007F89", "#FFFFFF"),
        new("Video Store", false, "#071A4A", "#0D2563", "#1B3A8A", "#3D5FB5", "#143075", "#2448A5", "#FFFFFF", "#B4C6F2", "#FFD21F", "#1B1400", "#FF5A4F", "#5FD0FF", "#0F3FB8", "#FFFFFF"),
        new("Slime", false, "#12210A", "#1B3010", "#2E4E1A", "#4E7A2E", "#243F15", "#3A6420", "#F6FFE8", "#BCD6A0", "#FF9330", "#261000", "#9BF01F", "#C77BFF", "#3A6F12", "#FFFFFF"),
        new("Lights Out", false, "#121318", "#1A1C23", "#2A2D38", "#4A4F62", "#232630", "#343848", "#F2F3F5", "#A9AFBC", "#FF8A5C", "#1F0E06", "#4A4F62", "#A9AFBC", "#1A1C23", "#F2F3F5"),
    ];

    public static Theme Named(string? name) => All.FirstOrDefault(t => t.Name == name) ?? All[0];

    // For the round buttons that pick a theme.
    public Brush BannerBrush => Solid(Banner);
    public Brush AccentBrush => Solid(Accent);
    public Brush PopBrush => Solid(Pop);

    /// <summary>What a screen reader says.</summary>
    public override string ToString() => Name;

    public void Apply()
    {
        var resources = Application.Current.Resources;
        foreach (var (key, color) in new[]
        {
            ("Page", Page), ("Panel", Panel), ("Control", Control), ("Track", Track), ("Hover", Hover), ("Selected", Selected),
            ("Text", Text), ("QuietText", QuietText), ("Accent", Accent), ("OnAccent", OnAccent), ("Pop", Pop), ("Banner", Banner), ("OnBanner", OnBanner),
        })
            resources[key + "Brush"] = Solid(color);
        resources["ConfettiBrush"] = Confetti();
        var shadow = new DropShadowEffect { BlurRadius = 0, ShadowDepth = 4, Direction = 315, Color = Solid(IsLight ? Text : Page).Color };
        shadow.Freeze();
        resources["LogoShadow"] = shadow;
    }

    /// <summary>Squiggles, triangles and zigzags, repeated along the banner.</summary>
    private DrawingBrush Confetti()
    {
        var shapes = new DrawingGroup();
        void Fill(string color, string shape) => shapes.Children.Add(new GeometryDrawing(Solid(color), null, Geometry.Parse(shape)));
        void Line(string color, string shape) => shapes.Children.Add(new GeometryDrawing(null,
            new Pen(Solid(color), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(shape)));

        Fill("#00000000", "M0,0 H360 V84 H0 Z"); // keeps the tile its full size
        Line(Pop, "M20,30 q8,-16 16,0 t16,0 t16,0 t16,0");
        Fill(Spark, "M112,62 L134,24 L152,64 Z");
        Line(Accent, "M176,24 l11,14 l11,-14 l11,14 l11,-14 l11,14");
        Fill(Pop, "M196,66 a8,8 0 1 0 16,0 a8,8 0 1 0 -16,0 Z");
        Line(Spark, "M252,60 q8,-16 16,0 t16,0 t16,0");
        Fill(Accent, "M62,56 L82,50 L88,70 L68,76 Z");
        Line(Pop, "M314,20 L338,28 L318,46 Z");
        Fill(Accent, "M274,18 a6,6 0 1 0 12,0 a6,6 0 1 0 -12,0 Z");

        var brush = new DrawingBrush(shapes) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 360, 84), ViewportUnits = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Solid(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
