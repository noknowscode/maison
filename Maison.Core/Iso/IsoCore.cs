// Port of kit/builder.js (Maison home builder v3), core: camera, geometry, scene items,
// camera-independent preparation, painter's order and projection.
// The port keeps the JS structure function for function so the two can be diffed, and points stay
// double[] (x, y, z) as in the JS. Golden tests in Maison.Core.Tests compare render output with builder.js.
namespace Maison.Core.Iso;

/// <summary>A list of 3D points that can carry a facing normal, like a JS array with an `.n` property.</summary>
public sealed class Poly : List<double[]>
{
    public Poly() { }
    public Poly(IEnumerable<double[]> pts) : base(pts) { }
    public double[]? N { get; set; }
}

public sealed class Face3
{
    public Face3(List<double[]> p, bool cap) { P = p; Cap = cap; }
    public List<double[]> P { get; }
    public bool Cap { get; }
}

/// <summary>A drawable part of a composite item (a window or door drawn in a fixed order on one face).</summary>
public sealed class Part
{
    public string T = "poly";
    public List<double[]>? Pts;
    public string C = "";
    public double[]? N;
    public List<double[][]>? Segs;
    public double[]? P;
    public double R;
}

/// <summary>One scene item. K mirrors the JS kinds: s solid, d decal, l line, L segments, M multi-polygon, G grain, o dot, C composite, g group.</summary>
public sealed class SceneItem
{
    public char K;
    public List<Face3>? F;
    public string M = "";
    public bool Sm;
    public List<double[]>? P;
    public int S;
    public bool L;
    public string X = "";
    public double[]? N;
    public bool Two;
    public string C = "";
    public List<double[][]>? Segs;
    public List<List<double[]>>? Polys;
    public List<double[]>? Pts;
    public double[]? Dot;
    public double R;
    public List<Part>? Parts;
    public List<double[]>? Sp;
    public List<SceneItem>? Items;
    public bool Ground;
}

public sealed class Rect2 { public double X0, Y0, X1, Y1; public Rect2(double x0, double y0, double x1, double y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; } }

public sealed class Anchors
{
    public double[] Home = { 0, 0, 0 };
    public double[]? Unit;
    public double[] UnitN = { 0, 1, 0 };
}

public sealed class ShadowSpec { public double[] C = { 0, 0, 0 }; public double Rx; }

public sealed partial class Scene
{
    public List<SceneItem> Items { get; } = new();
    public List<Rect2> Ground { get; } = new();
    public Anchors Anchor { get; } = new();
    public ShadowSpec Shadow { get; set; } = new();
    /// <summary>Named points on the island, used to place beacons on real parts (meter, mailbox, chimney...).</summary>
    public Dictionary<string, double[]> Marks { get; } = new();
    internal Prepared? Prep;

    public void Solid(List<Face3> f, string m, bool smooth = false) => Items.Add(new SceneItem { K = 's', F = f, M = m, Sm = smooth });
    public void Decal(List<double[]> pts, string m, int s = 0, bool line = true, string extra = "", double[]? n = null, bool two = false)
        => Items.Add(new SceneItem { K = 'd', P = pts, M = m, S = s, L = line, X = extra ?? "", N = n ?? (pts as Poly)?.N, Two = two });
    public void Line(List<double[]> pts, string c = "", double[]? n = null) => Items.Add(new SceneItem { K = 'l', P = pts, C = c ?? "", N = n });
    public void Segs(List<double[][]> segs, string c = "", double[]? n = null) { if (segs.Count > 0) Items.Add(new SceneItem { K = 'L', Segs = segs, C = c ?? "", N = n }); }
    public void Multi(List<List<double[]>> polys, string c, double[]? n = null) { if (polys.Count > 0) Items.Add(new SceneItem { K = 'M', Polys = polys, C = c, N = n ?? (polys[0] as Poly)?.N }); }
    public void Grain(List<double[]> pts, string c, double[]? n = null) { if (pts.Count > 0) Items.Add(new SceneItem { K = 'G', Pts = pts, C = c, N = n }); }
    public void DotAt(double[] p, double r = 0.5, double[]? n = null) => Items.Add(new SceneItem { K = 'o', Dot = p, R = r == 0 ? 0.5 : r, N = n });
    public void Comp(List<Part> parts, double[]? n, List<double[]> sortPts) => Items.Add(new SceneItem { K = 'C', Parts = parts, N = n, Sp = sortPts });
    public void Group(Action fn)
    {
        var at = Items.Count; fn();
        var subs = Items.GetRange(at, Items.Count - at); Items.RemoveRange(at, Items.Count - at);
        if (subs.Count > 0) Items.Add(new SceneItem { K = 'g', Items = subs });
    }
}

/// <summary>A wall face: 'y' faces sit at y = at (u runs along x), 'x' faces at x = at (u runs along y).</summary>
public sealed class WallFace
{
    public readonly char Fk; public readonly double At; public readonly int Sg; public readonly double[] N, U; public readonly int Sh;
    public WallFace(char f, double at, int sign = 1)
    {
        Fk = f; At = at; Sg = sign == 0 ? 1 : sign;
        N = f == 'y' ? new double[] { 0, Sg, 0 } : new double[] { Sg, 0, 0 };
        U = f == 'y' ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 };
        Sh = IsoMath.ShadeOf(N);
    }
    public double[] P(double u, double z, double off = 0) { var o = off * Sg; return Fk == 'y' ? new[] { u, At + o, z } : new[] { At + o, u, z }; }
    public Poly Quad(double u0, double u1, double z0, double z1, double off = 0) => new(new[] { P(u0, z0, off), P(u1, z0, off), P(u1, z1, off), P(u0, z1, off) }) { N = N };
    public List<Face3> Box(double u0, double u1, double z0, double z1, double o0, double o1)
    {
        double a = At + o0 * Sg, b = At + o1 * Sg, lo = Math.Min(a, b), hi = Math.Max(a, b);
        return Fk == 'y' ? IsoMath.Box(u0, lo, z0, u1, hi, z1) : IsoMath.Box(lo, u0, z0, hi, u1, z1);
    }
    public int Shade(int d = 0) => IsoMath.ClampS(Sh + d);
    public int GlassShade() => Sh <= 1 ? 0 : 1;
}

public sealed class Camera
{
    public double SA, CA, SE, CE, K, Ox, Oy; public double[] V = new double[3];
}

public static class IsoMath
{
    public const double D2R = Math.PI / 180, DEF_AZ = 50, DEF_EL = 30, EPS = 0.01;
    public static readonly double[] LIGHT = Norm(new[] { -0.3, 0.85, 1.2 });

    /// <summary>JavaScript Math.round: halves round toward +infinity.</summary>
    public static double JsRound(double x) => Math.Floor(x + 0.5);
    public static double[] Norm(double[] v) { var l = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]); if (l == 0) l = 1; return new[] { v[0] / l, v[1] / l, v[2] / l }; }
    public static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    public static Camera CamOf(double az, double el)
    {
        double a = az * D2R, e = el * D2R;
        return new Camera { SA = Math.Sin(a), CA = Math.Cos(a), SE = Math.Sin(e), CE = Math.Cos(e), V = new[] { Math.Cos(a) * Math.Cos(e), Math.Sin(a) * Math.Cos(e), Math.Sin(e) } };
    }
    public static double[] Proj(double[] p, Camera c) => new[] { c.Ox + (p[0] * c.SA - p[1] * c.CA) * c.K, c.Oy + ((p[0] * c.CA + p[1] * c.SA) * c.SE - p[2] * c.CE) * c.K };
    public static double R1(double n) => JsRound(n * 10) / 10;
    public static double Hash(double a, double b) { var h = Math.Sin(a * 127.1 + b * 311.7) * 43758.5453; return h - Math.Floor(h); }
    public static int ShadeOf(double[] n) { var l = Dot(n, LIGHT); return l >= 0.78 ? 0 : l >= 0.5 ? 1 : l >= 0.2 ? 2 : 3; }
    public static int ClampS(int s) => Math.Max(0, Math.Min(3, s));

    // ---------- geometry ----------
    public static List<Face3> Prism(char axis, IList<double[]> prof, double a0, double a1)
    {
        double[] To3(double u, double v, double a) => axis == 'x' ? new[] { a, u, v } : axis == 'y' ? new[] { u, a, v } : new[] { u, v, a };
        var c0 = prof.Select(q => To3(q[0], q[1], a0)).ToList();
        var c1 = prof.Select(q => To3(q[0], q[1], a1)).ToList();
        var f = new List<Face3> { new(c0, true), new(c1, true) };
        for (int i = 0; i < prof.Count; i++) { int j = (i + 1) % prof.Count; f.Add(new(new List<double[]> { c0[i], c0[j], c1[j], c1[i] }, false)); }
        return f;
    }
    public static List<Face3> Box(double x0, double y0, double z0, double x1, double y1, double z1)
        => Prism('z', new[] { new[] { x0, y0 }, new[] { x1, y0 }, new[] { x1, y1 }, new[] { x0, y1 } }, z0, z1);
    public static List<Face3> Loft(IList<double[]> r0, double z0, IList<double[]> r1, double z1)
    {
        var c0 = r0.Select(q => new[] { q[0], q[1], z0 }).ToList(); var c1 = r1.Select(q => new[] { q[0], q[1], z1 }).ToList();
        var f = new List<Face3> { new(c0, true), new(c1, true) };
        for (int i = 0; i < r0.Count; i++) { int j = (i + 1) % r0.Count; f.Add(new(new List<double[]> { c0[i], c0[j], c1[j], c1[i] }, false)); }
        return f;
    }
    public static List<double[]> Ngon(double cx, double cy, double r, int n, double rot = 0)
    {
        var o = new List<double[]>();
        for (int i = 0; i < n; i++) { var a = rot + (double)i / n * Math.PI * 2; o.Add(new[] { cx + r * Math.Cos(a), cy + r * Math.Sin(a) }); }
        return o;
    }
    public static List<double[]> RectRing(double x0, double y0, double x1, double y1) => new() { new[] { x0, y0 }, new[] { x1, y0 }, new[] { x1, y1 }, new[] { x0, y1 } };
    public static List<double[]> RoundRect(double x, double y, double w, double d, double r, int steps)
    {
        var o = new List<double[]>();
        var cs = new[] { new[] { x + w - r, y + r, -90 }, new[] { x + w - r, y + d - r, 0 }, new[] { x + r, y + d - r, 90 }, new[] { x + r, y + r, 180 } };
        for (int c = 0; c < 4; c++) for (int s = 0; s <= steps; s++) { var a = (cs[c][2] + 90.0 * s / steps) * D2R; o.Add(new[] { cs[c][0] + r * Math.Cos(a), cs[c][1] + r * Math.Sin(a) }); }
        return o;
    }
    public static List<Face3> Faces(IEnumerable<List<double[]>> list) => list.Select(p => new Face3(p, true)).ToList();
    public static double[] P3(double x, double y, double z) => new[] { x, y, z };
    public static double[] P2(double x, double y) => new[] { x, y };

    internal static double[] Newell(IList<double[]> pts)
    {
        double nx = 0, ny = 0, nz = 0;
        for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; nx += (a[1] - b[1]) * (a[2] + b[2]); ny += (a[2] - b[2]) * (a[0] + b[0]); nz += (a[0] - b[0]) * (a[1] + b[1]); }
        return Norm(new[] { nx, ny, nz });
    }
    internal static double[] Mean(IList<double[]> pts) { double x = 0, y = 0, z = 0; foreach (var p in pts) { x += p[0]; y += p[1]; z += p[2]; } return new[] { x / pts.Count, y / pts.Count, z / pts.Count }; }
    internal static (long, long, long) Key(double[] p) => ((long)JsRound(p[0] * 50), (long)JsRound(p[1] * 50), (long)JsRound(p[2] * 50));
    internal static List<double[]> Uniq(IEnumerable<double[]> pts) { var seen = new HashSet<(long, long, long)>(); var o = new List<double[]>(); foreach (var p in pts) if (seen.Add(Key(p))) o.Add(p); return o; }
    internal static List<double[]> PlaneHull(List<double[]> pts, double[] n)
    {
        var a = Math.Abs(n[2]) < 0.9 ? new double[] { 0, 0, 1 } : new double[] { 1, 0, 0 };
        var u = Norm(new[] { n[1] * a[2] - n[2] * a[1], n[2] * a[0] - n[0] * a[2], n[0] * a[1] - n[1] * a[0] });
        var v = new[] { n[1] * u[2] - n[2] * u[1], n[2] * u[0] - n[0] * u[2], n[0] * u[1] - n[1] * u[0] };
        var flat = pts.Select(p => (q: new[] { Dot(p, u), Dot(p, v) }, p)).ToList();
        return Hull2(flat).Select(t => t.p).ToList();
    }
    internal static List<(double[] q, double[] p)> Hull2(List<(double[] q, double[] p)> pts)
    {
        var s = pts.OrderBy(t => t.q[0]).ThenBy(t => t.q[1]).ToList();
        if (s.Count < 3) return s;
        static double Cr((double[] q, double[] p) o, (double[] q, double[] p) a, (double[] q, double[] p) b) => (a.q[0] - o.q[0]) * (b.q[1] - o.q[1]) - (a.q[1] - o.q[1]) * (b.q[0] - o.q[0]);
        var lo = new List<(double[] q, double[] p)>(); var up = new List<(double[] q, double[] p)>();
        foreach (var p in s) { while (lo.Count >= 2 && Cr(lo[^2], lo[^1], p) <= 0) lo.RemoveAt(lo.Count - 1); lo.Add(p); }
        for (int i = s.Count - 1; i >= 0; i--) { var p = s[i]; while (up.Count >= 2 && Cr(up[^2], up[^1], p) <= 0) up.RemoveAt(up.Count - 1); up.Add(p); }
        lo.RemoveAt(lo.Count - 1); up.RemoveAt(up.Count - 1);
        lo.AddRange(up);
        return lo;
    }
    internal static List<double[]> Hull2(List<double[]> pts) => Hull2(pts.Select(q => (q, q)).ToList()).Select(t => t.q).ToList();
    /// <summary>Do two convex outlines on screen overlap (by more than a hair)?</summary>
    internal static bool Overlap2(List<double[]> A, List<double[]> B)
    {
        for (int w = 0; w < 2; w++)
        {
            var P = w == 0 ? A : B;
            for (int i = 0; i < P.Count; i++)
            {
                var a = P[i]; var b = P[(i + 1) % P.Count]; double nx = a[1] - b[1], ny = b[0] - a[0], l = Math.Sqrt(nx * nx + ny * ny);
                if (l < 1e-6) continue; nx /= l; ny /= l;
                double amin = 1e9, amax = -1e9, bmin = 1e9, bmax = -1e9;
                foreach (var q in A) { var v = q[0] * nx + q[1] * ny; if (v < amin) amin = v; if (v > amax) amax = v; }
                foreach (var q in B) { var v = q[0] * nx + q[1] * ny; if (v < bmin) bmin = v; if (v > bmax) bmax = v; }
                if (amax < bmin + 0.25 || bmax < amin + 0.25) return false;
            }
        }
        return true;
    }
    internal static List<double[]> AllPts(SceneItem it) => it.K switch
    {
        's' => it.F!.SelectMany(f => f.P).ToList(),
        'd' or 'l' => it.P!,
        'L' => it.Segs!.SelectMany(s => s).ToList(),
        'M' => it.Polys!.SelectMany(p => p).ToList(),
        'G' => it.Pts!,
        'o' => new List<double[]> { it.Dot! },
        'C' => it.Sp!,
        'g' => it.Items!.SelectMany(AllPts).ToList(),
        _ => new List<double[]>(),
    };
}
