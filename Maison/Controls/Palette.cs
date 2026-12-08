using SkiaSharp;

namespace Maison.Controls;

/// <summary>The island's materials (kit/palette.mjs) and its line styles, by day and by night.
/// Night colours are derived from day ones by a fixed lightness map; lit windows glow warm.</summary>
public static class Palette
{
    static readonly Dictionary<string, (string A, string B)> Fixed = new()
    {
        ["stone"] = ("#F0EBE4", "#C7BDB1"), ["trim"] = ("#FFFFFF", "#E0D8CF"), ["glass"] = ("#E6EBEE", "#C3CCD2"), ["mine"] = ("#F6DE9C", "#E3BE70"),
        ["metal"] = ("#ECEAE6", "#B8B3AC"), ["wood"] = ("#E4D2BC", "#B79F86"), ["deck"] = ("#E9DBC8", "#BFA88E"), ["foliage"] = ("#D9E0CC", "#A5B292"),
        ["leaf"] = ("#DDE3CB", "#AAB78F"), ["paint"] = ("#EBD5CB", "#C2A194"), ["solar"] = ("#7D8894", "#545D68"), ["rock"] = ("#DCD2C6", "#ADA093"),
        ["earth"] = ("#E6DACB", "#BDAC98"), ["grass"] = ("#E5E9DB", "#BDC5AE"), ["w-nbr0"] = ("#F1EEEA", "#CDC6BE"), ["w-nbr1"] = ("#ECE9E5", "#C7C0B8"),
        ["b-nbr0"] = ("#E2DCD4", "#B9B0A6"), ["b-nbr1"] = ("#DDD6CE", "#B3A99F"), ["glassdoor"] = ("#E2E8EC", "#BCC7CE"), ["nbrroof"] = ("#E2DDD7", "#B8B0A7"),
        ["nbrdoor"] = ("#DCD6CF", "#B3ABA2"), ["rail"] = ("#F4F1ED", "#D9D2CA"), ["minerail"] = ("#F6E7BF", "#E2CB90"), ["water"] = ("#D3E7E5", "#93BBB9"),
        ["pooltile"] = ("#EEF4F3", "#BCCFCD"),
    };
    static readonly Dictionary<string, (string, string)> Walls = new()
    {
        ["plaster"] = ("#FBF8F4", "#D8CEC3"), ["fog"] = ("#EEF1F2", "#C1C9CE"), ["sage"] = ("#E8ECDF", "#B7C2A8"), ["butter"] = ("#F7F0D9", "#D6C8A0"),
        ["clay"] = ("#EED8CD", "#C49F8F"), ["buff"] = ("#EFE4D0", "#C9B596"), ["charcoal"] = ("#6A6662", "#3E3B38"),
    };
    static readonly Dictionary<string, (string, string)> Bricks = new()
    {
        ["plaster"] = ("#F2EEE8", "#C9BFB2"), ["fog"] = ("#DADFE2", "#A3ADB4"), ["sage"] = ("#D2DAC5", "#9DAA8A"), ["butter"] = ("#EBDBAC", "#BFA872"),
        ["clay"] = ("#DCB09F", "#A4796A"), ["buff"] = ("#E2CFAC", "#B19873"), ["charcoal"] = ("#5C5854", "#363331"),
    };
    static readonly Dictionary<string, (string, string)> Roofs = new() { ["slate"] = ("#E2DAD1", "#B3A699"), ["graphite"] = ("#9A958F", "#605B56"), ["copper"] = ("#D6E2DC", "#A2B6AC"), ["terracotta"] = ("#EACFC2", "#C0998A") };
    static readonly Dictionary<string, (string, string)> Doors = new() { ["oak"] = ("#E4CFB5", "#B99C7E"), ["ink"] = ("#55514D", "#33302E"), ["sage"] = ("#CDD7C1", "#9CAB8B"), ["blush"] = ("#EBCDC2", "#C29C8E"), ["mist"] = ("#CCD8E1", "#97A9B8"), ["butter"] = ("#F0DFA4", "#CDB774") };
    static readonly Dictionary<string, (string, string)> NightGlow = new() { ["glass"] = ("#F6DC98", "#E6BE6E"), ["mine"] = ("#FBE8B4", "#F0CC80"), ["glassdoor"] = ("#F2D896", "#DDB86A") };

    public static SKColor Hex(string h) => SKColor.Parse(h);
    static SKColor Mix(SKColor a, SKColor b, double t) => new((byte)Math.Round(a.Red + (b.Red - a.Red) * t), (byte)Math.Round(a.Green + (b.Green - a.Green) * t), (byte)Math.Round(a.Blue + (b.Blue - a.Blue) * t));
    static byte Dim(byte c) => (byte)Math.Clamp(16 + (c - 170) * 0.66, 10, 255);
    static SKColor Night(SKColor c) => new(Dim(c.Red), Dim(c.Green), Dim(c.Blue));

    static (string, string)? Pair(string mat)
    {
        if (Fixed.TryGetValue(mat, out var f)) return f;
        if (mat.Length > 2 && mat[1] == '-')
        {
            var key = mat[2..];
            var map = mat[0] switch { 'w' => Walls, 'b' => Bricks, 'r' => Roofs, 'd' => Doors, _ => null };
            if (map != null && map.TryGetValue(key, out var v)) return v;
        }
        return null;
    }

    static readonly Dictionary<(string, int, bool), SKColor> Cache = new();
    /// <summary>A material at one of four shades (0 lit, 3 in shade).</summary>
    public static SKColor Material(string mat, int shade, bool night)
    {
        if (Cache.TryGetValue((mat, shade, night), out var c)) return c;
        if (night && NightGlow.TryGetValue(mat, out var g)) c = Mix(Hex(g.Item1), Hex(g.Item2), shade / 3.0);
        else
        {
            var pr = Pair(mat) ?? ("#E0DCD6", "#B5AEA6");
            c = Mix(Hex(pr.Item1), Hex(pr.Item2), shade / 3.0);
            if (night) c = Night(c);
        }
        Cache[(mat, shade, night)] = c;
        return c;
    }

    /// <summary>Swatch colour for a choice in onboarding (lightest shade, by day).</summary>
    public static SKColor Swatch(string prefix, string key) => Material(prefix + "-" + key, 0, false);

    public static SKColor Line(bool night) => night ? new SKColor(237, 231, 225, 72) : new SKColor(31, 31, 30, 140);
    public static SKColor Ink(bool night) => night ? Hex("#EDE7E1") : Hex("#1F1F1E");
    public static SKColor Card(bool night) => night ? Hex("#252422") : Hex("#FBF8F5");

    /// <summary>Stroke colour and width for an edge class ("e", "e faint", "e mull"...).</summary>
    public static (SKColor Color, float Width) Edge(string kind, bool night) => kind switch
    {
        "faint" => (night ? new SKColor(237, 231, 225, 26) : new SKColor(31, 31, 30, 41), 0.7f),
        "tex" => (night ? new SKColor(237, 231, 225, 30) : new SKColor(31, 31, 30, 56), 0.7f),
        "tex-l" => (new SKColor(255, 255, 255, (byte)(night ? 22 : 46)), 0.7f),
        "lite" => (new SKColor(255, 255, 255, (byte)(night ? 40 : 89)), 0.7f),
        "mull" => (night ? new SKColor(237, 231, 225, 64) : new SKColor(31, 31, 30, 122), 0.55f),
        "rail" => (night ? new SKColor(237, 231, 225, 70) : new SKColor(31, 31, 30, 128), 0.5f),
        "mortar" => (night ? new SKColor(0, 0, 0, 80) : new SKColor(253, 250, 245, 217), 0.55f),
        "mortar-d" => (night ? new SKColor(237, 231, 225, 26) : new SKColor(31, 31, 30, 51), 0.5f),
        _ => (Line(night), 0.7f),
    };

    /// <summary>Flat overlays: siding shadow bands, odd bricks, window glints, stipple.</summary>
    public static SKColor Overlay(string kind, bool night) => kind switch
    {
        "band" => night ? new SKColor(0, 0, 0, 46) : new SKColor(31, 31, 30, 19),
        "brickdk" => night ? new SKColor(0, 0, 0, 51) : new SKColor(31, 31, 30, 26),
        "bricklt" => new SKColor(255, 255, 255, (byte)(night ? 15 : 71)),
        "glint" => new SKColor(255, 255, 255, (byte)(night ? 46 : 158)),
        "stip" => night ? new SKColor(237, 231, 225, 36) : new SKColor(31, 31, 30, 51),
        "stip-l" => new SKColor(255, 255, 255, (byte)(night ? 20 : 36)),
        _ => SKColors.Transparent,
    };

    public static readonly SKColor GlassRail = new(214, 226, 232, 128);

    /// <summary>A domain's own colour at full strength: the glow's hue, deep enough to stand 3.6:1 or more against both
    /// the ink it replaces and the page behind it, in either theme (a focused bar segment).</summary>
    public static SKColor Deep(Domain d) => Hex(d switch
    {
        Domain.Power => "#8B752E", Domain.Bills => "#4A7CA4", Domain.Taxes => "#8A66BA", Domain.Care => "#5E813A", _ => "#B06342",
    });

    /// <summary>Domain glow colours (the light pool behind a focused part) and washes (beacon rings).</summary>
    public static SKColor Glow(Domain d, bool night) => Hex((night, d) switch
    {
        (false, Domain.Power) => "#E9D38C", (false, Domain.Bills) => "#B9CCDB", (false, Domain.Taxes) => "#CEC6D9", (false, Domain.Care) => "#BFCEB0", (false, _) => "#E3C2B4",
        (true, Domain.Power) => "#F3D58C", (true, Domain.Bills) => "#8DAEC6", (true, Domain.Taxes) => "#A99FBD", (true, Domain.Care) => "#A0B690", (true, _) => "#D6A894",
    });
}
