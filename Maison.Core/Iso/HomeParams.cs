namespace Maison.Core.Iso;

/// <summary>The choices that shape a home on the island (builder.js DEF). Value equality makes it a cache key.</summary>
public sealed record HomeParams
{
    public string Type { get; init; } = "storey2";
    public string Roof { get; init; } = "gable";
    public string Garage { get; init; } = "none";
    public string Porch { get; init; } = "stoop";
    public string Wall { get; init; } = "siding";
    public string WallColor { get; init; } = "plaster";
    public string RoofColor { get; init; } = "slate";
    public string Door { get; init; } = "oak";
    public int Trees { get; init; } = 2;
    public bool Hedge { get; init; } = true;
    public bool Fence { get; init; }
    public bool Chimney { get; init; } = true;
    public bool Solar { get; init; }
    public bool Pool { get; init; }
    public int Unit { get; init; } = 1;
    public int Floor { get; init; } = 2;
    public int Floors { get; init; } = 14;
    public string Side { get; init; } = "left";
    public bool Planters { get; init; } = true;
}

public sealed record HomeType(string Key, string Label, string Group, string Blurb, string[] Roofs, bool House = false, bool Row = false, int Stack = 0, bool Condo = false, bool Tall = false);

public static class HomeOptions
{
    public static readonly IReadOnlyList<HomeType> Types = new[]
    {
        new HomeType("bungalow", "Bungalow", "House", "One floor", new[] { "gable", "hip", "flat" }, House: true),
        new HomeType("storey2", "Two-storey", "House", "Two floors", new[] { "gable", "hip", "flat" }, House: true),
        new HomeType("cottage", "Cottage", "House", "1½ storeys", new[] { "gable", "hip" }, House: true),
        new HomeType("townhouse", "Townhouse", "Attached", "In a row", new[] { "gable", "flat" }, Row: true),
        new HomeType("plex", "Plex", "Attached", "2–3 flats", new[] { "flat" }, Stack: 3),
        new HomeType("lowrise", "Low-rise", "Building", "Condo", new[] { "flat" }, Stack: 4, Condo: true),
        new HomeType("tower", "Tower", "Building", "High-rise", new[] { "flat" }, Condo: true, Tall: true),
    };
    public static HomeType TypeOf(string key) => Types.FirstOrDefault(t => t.Key == key) ?? Types[1];

    public static readonly IReadOnlyList<(string Key, string Label)> Walls = new[] { ("plaster", "Plaster"), ("fog", "Fog"), ("sage", "Sage"), ("butter", "Butter"), ("clay", "Clay"), ("buff", "Buff"), ("charcoal", "Charcoal") };
    public static readonly IReadOnlyList<(string Key, string Label)> Roofs = new[] { ("slate", "Slate"), ("graphite", "Graphite"), ("copper", "Copper"), ("terracotta", "Terracotta") };
    public static readonly IReadOnlyList<(string Key, string Label)> Doors = new[] { ("oak", "Oak"), ("ink", "Ink"), ("sage", "Sage"), ("blush", "Blush"), ("mist", "Mist"), ("butter", "Butter") };
    public static readonly IReadOnlyList<(string Key, string Label)> Textures = new[] { ("siding", "Siding"), ("brick", "Brick"), ("boards", "Boards"), ("smooth", "Smooth") };

    /// <summary>builder.js normalize(): keeps choices consistent with the type (no pool or garage on a condo, and so on).</summary>
    public static HomeParams Normalize(HomeParams p)
    {
        var t = TypeOf(p.Type);
        var q = p with { Type = t.Key };
        if (!t.Roofs.Contains(q.Roof)) q = q with { Roof = t.Roofs[0] };
        if (!t.House) q = q with { Garage = "none", Pool = false };
        if (t.Condo) q = q with { Porch = "none", Chimney = false, Fence = false, Hedge = false };
        if (q.Type == "townhouse") { q = q with { Unit = Math.Max(0, Math.Min(2, q.Unit)) }; if (q.Porch == "porch") q = q with { Porch = "stoop" }; }
        if (q.Type == "plex") q = q with { Floor = Math.Max(1, Math.Min(3, q.Floor)), Chimney = false, Porch = "none" };
        if (q.Type == "lowrise") q = q with { Floor = Math.Max(1, Math.Min(4, q.Floor)) };
        if (q.Type == "tower") { var fl = Math.Max(6, Math.Min(24, q.Floors)); q = q with { Floors = fl, Floor = Math.Max(1, Math.Min(fl, q.Floor)) }; }
        return q;
    }

    /// <summary>builder.js random(): a plausible home of the same type.</summary>
    public static HomeParams Random(HomeParams p, Func<double>? rnd = null)
    {
        rnd ??= System.Random.Shared.NextDouble;
        T Pick<T>(IReadOnlyList<T> a) => a[(int)Math.Floor(rnd() * a.Count)];
        var t = TypeOf(p.Type);
        var q = p with
        {
            Roof = Pick(t.Roofs), Wall = Pick(new[] { "siding", "brick", "boards", "smooth" }),
            WallColor = Pick(Walls).Key, RoofColor = Pick(Roofs).Key, Door = Pick(Doors).Key,
        };
        if (t.House) q = q with { Garage = Pick(new[] { "none", "single", "double" }), Porch = Pick(new[] { "none", "stoop", "porch" }), Chimney = rnd() > 0.4 };
        q = q with { Trees = (int)Math.Floor(rnd() * 4), Hedge = rnd() > 0.5, Fence = !t.Condo && rnd() > 0.6, Solar = rnd() > 0.6, Pool = t.House && rnd() > 0.75 };
        if (q.Type == "townhouse") q = q with { Unit = (int)Math.Floor(rnd() * 3) };
        return Normalize(q);
    }
}
