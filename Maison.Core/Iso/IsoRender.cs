using System.Globalization;
using System.Text;
using static Maison.Core.Iso.IsoMath;

namespace Maison.Core.Iso;

/// <summary>One subpath on screen: a polygon or polyline (flat x,y pairs), a circle (cx, cy, r) or a zero-length grain point (x, y).</summary>
public readonly record struct SubPath(char Kind, double[] Xy, bool Closed);

/// <summary>One styled path, the counterpart of one SVG path in builder.js (Cls is its class list).</summary>
public sealed class DrawOp
{
    public DrawOp(string cls) { Cls = cls; }
    public string Cls { get; }
    public List<SubPath> Subs { get; } = new();

    /// <summary>The SVG path data builder.js would emit, for golden tests.</summary>
    public string ToSvg()
    {
        var sb = new StringBuilder();
        string F(double v) { var r = R1(v); if (r == 0) r = 0; return r.ToString("0.#", CultureInfo.InvariantCulture); }
        foreach (var s in Subs)
        {
            if (s.Kind == 'c')
            {
                double rr = s.Xy[2];
                sb.Append('M').Append(F(s.Xy[0] - rr)).Append(' ').Append(F(s.Xy[1])).Append('a').Append(F(rr)).Append(' ').Append(F(rr)).Append(" 0 1 0 ").Append(F(2 * rr)).Append(" 0a")
                  .Append(F(rr)).Append(' ').Append(F(rr)).Append(" 0 1 0 ").Append(F(-2 * rr)).Append(" 0");
            }
            else if (s.Kind == 'h') sb.Append('M').Append(F(s.Xy[0])).Append(' ').Append(F(s.Xy[1])).Append("h0");
            else
            {
                for (int i = 0; i < s.Xy.Length; i += 2) sb.Append(i == 0 ? 'M' : 'L').Append(F(s.Xy[i])).Append(' ').Append(F(s.Xy[i + 1]));
                if (s.Closed) sb.Append('Z');
            }
        }
        return sb.ToString();
    }
}

public sealed record ScreenPoint(double X, double Y);
public sealed record UnitPoint(double X, double Y, bool Facing);
public sealed record ShadowOval(double Cx, double Cy, double Rx, double Ry);

public sealed class RenderResult
{
    public required List<DrawOp> Paths { get; init; }
    public double K { get; init; }
    public double Az { get; init; }
    public double El { get; init; }
    public required ScreenPoint Home { get; init; }
    public UnitPoint? Unit { get; init; }
    public required ShadowOval Shadow { get; init; }
    public required Camera Cam { get; init; }
    /// <summary>Project any world point with this render's camera.</summary>
    public ScreenPoint Project(double[] p) { var q = Proj(p, Cam); return new ScreenPoint(q[0], q[1]); }
    /// <summary>Does a part with this outward normal face the viewer?</summary>
    public bool Faces(double[] n, double min = 0.08) => Dot(n, Cam.V) > min;
}

public sealed class RenderOptions
{
    public double? Az, El, K, MaxK;
    public bool Authored;
}

internal sealed class Plane { public double[] N = null!; public double D; }
internal sealed class SolidFace { public List<double[]> P = null!; public bool Cap; public double[] N = null!; public int S; }
internal sealed class PrepEntry
{
    public SceneItem It = null!; public int Idx; public List<double[]> All = null!; public List<double[]> Pts = null!; public double[] C = null!;
    public bool Vol; public List<Plane> Planes = new(); public bool Planar; public List<SolidFace>? Faces; public List<PrepEntry>? Subs;
}
internal sealed class Prepared { public List<PrepEntry> List = null!; public double[] Lo = null!, Hi = null!, C = null!; public double FX0, FY0, FX1, FY1; }
internal sealed class Node { public PrepEntry E = null!; public List<DrawOp> Out = null!; public double[] Bb = null!; public List<double[]> Sp = null!; public List<double[]> Hull = null!; }

public static class IsoRender
{
    static List<SolidFace> SolidFaces(SceneItem it, List<double[]> pts, List<Plane>? planes)
    {
        var c = Mean(pts);
        return it.F!.Select(f =>
        {
            var n = Newell(f.P); var fc = Mean(f.P);
            if (Dot(n, new[] { fc[0] - c[0], fc[1] - c[1], fc[2] - c[2] }) < 0) n = new[] { -n[0], -n[1], -n[2] };
            planes?.Add(new Plane { N = n, D = Dot(n, f.P[0]) });
            return new SolidFace { P = f.P, Cap = f.Cap, N = n, S = ShadeOf(n) };
        }).ToList();
    }

    static PrepEntry PrepItem(SceneItem it, int idx)
    {
        var pts = AllPts(it);
        double[] lo = { 1e9, 1e9, 1e9 }, hi = { -1e9, -1e9, -1e9 };
        foreach (var p in pts) for (int a = 0; a < 3; a++) { if (p[a] < lo[a]) lo[a] = p[a]; if (p[a] > hi[a]) hi[a] = p[a]; }
        List<double[]> sp;
        if (it.K == 's') sp = Uniq(pts);
        else if (pts.Count > 12 && it.N != null && it.K != 'g') sp = PlaneHull(pts, it.N);
        else
        {
            sp = Uniq(pts);
            if (sp.Count > 24) sp = new() { P3(lo[0], lo[1], lo[2]), P3(hi[0], lo[1], lo[2]), P3(hi[0], hi[1], lo[2]), P3(lo[0], hi[1], lo[2]), P3(lo[0], lo[1], hi[2]), P3(hi[0], lo[1], hi[2]), P3(hi[0], hi[1], hi[2]), P3(lo[0], hi[1], hi[2]) };
        }
        var e = new PrepEntry { It = it, Idx = idx, All = pts, Pts = sp, C = new[] { (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2 }, Vol = it.K == 's' || it.K == 'g' };
        if (it.K == 's') e.Faces = SolidFaces(it, pts, e.Planes);
        else if (it.K == 'g') e.Subs = it.Items!.Select(PrepItem).ToList();
        else
        {
            var n = it.N;
            if (n == null && it.K == 'd') { n = Newell(it.P!); if (n[2] < 0) n = new[] { -n[0], -n[1], -n[2] }; it.N = n; }
            if (n != null) { e.Planar = true; e.Planes.Add(new Plane { N = n, D = Dot(n, (it.K == 'C' ? it.Sp! : pts)[0]) }); }
        }
        return e;
    }

    internal static Prepared Prep(Scene scene)
    {
        if (scene.Prep != null) return scene.Prep;
        double[] lo = { 1e9, 1e9, 1e9 }, hi = { -1e9, -1e9, -1e9 };
        var list = scene.Items.Select((it, idx) =>
        {
            var e = PrepItem(it, idx);
            foreach (var p in e.All) for (int a = 0; a < 3; a++) { if (p[a] < lo[a]) lo[a] = p[a]; if (p[a] > hi[a]) hi[a] = p[a]; }
            return e;
        }).ToList();
        var c = new[] { (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2 };
        // the extent around the pivot over a full turn at the default tilt, in units of k
        double x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
        for (int a = 0; a < 360; a += 30)
        {
            var cm = CamOf(DEF_AZ + a, DEF_EL); cm.K = 1;
            var pc = Proj(c, cm);
            foreach (var e in list) foreach (var p in e.Pts) { var q = Proj(p, cm); double x = q[0] - pc[0], y = q[1] - pc[1]; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        }
        scene.Prep = new Prepared { List = list, Lo = lo, Hi = hi, C = c, FX0 = x0, FY0 = y0, FX1 = x1, FY1 = y1 };
        return scene.Prep;
    }

    /// <summary>Does B sit wholly on one side of a plane of A? 1 when B is drawn after A, -1 before, 0 unknown.</summary>
    static int SepBy(PrepEntry A, PrepEntry B, double[] V)
    {
        foreach (var P in A.Planes)
        {
            int pos = 0, neg = 0;
            foreach (var q in B.Pts) { var s = Dot(P.N, q) - P.D; if (s > EPS) pos++; else if (s < -EPS) neg++; }
            if (pos > 0 && neg == 0) return Dot(P.N, V) > 0 ? 1 : -1;
            if (A.Planar && neg > 0 && pos == 0) return Dot(P.N, V) < 0 ? 1 : -1;
        }
        return 0;
    }

    /// <summary>Painter's order: constraints where two items overlap on screen and a plane separates them, then a topological sort preferring the authored order.</summary>
    static List<int> OrderOf(List<Node> nodes, double[] V, bool hull)
    {
        int n = nodes.Count; var after = new List<int>[n]; var indeg = new int[n];
        for (int i = 0; i < n; i++) after[i] = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var A = nodes[i];
            for (int j = i + 1; j < n; j++)
            {
                var B = nodes[j];
                if (A.Bb[2] < B.Bb[0] || B.Bb[2] < A.Bb[0] || A.Bb[3] < B.Bb[1] || B.Bb[3] < A.Bb[1]) continue;
                if (hull && !Overlap2(A.Hull, B.Hull)) continue;
                var rel = SepBy(A.E, B.E, V);
                if (rel == 0) rel = -SepBy(B.E, A.E, V);
                // everything stands on the ground, or is seen through a hole in it
                if (rel == 0 && A.E.It.Ground != B.E.It.Ground) rel = A.E.It.Ground ? 1 : -1;
                // two bodies no plane can part: the nearer centre is drawn last
                if (rel == 0 && A.E.Vol && B.E.Vol) rel = Dot(A.E.C, V) <= Dot(B.E.C, V) ? 1 : -1;
                if (rel == 1) { after[i].Add(j); indeg[j]++; } else if (rel == -1) { after[j].Add(i); indeg[i]++; }
            }
        }
        var heap = new PriorityQueue<int, int>(); var done = new bool[n]; var seq = new List<int>(n);
        for (int q = 0; q < n; q++) if (indeg[q] == 0) heap.Enqueue(q, q);
        while (seq.Count < n)
        {
            if (heap.Count == 0) { for (int z = 0; z < n; z++) if (!done[z]) { indeg[z] = 0; heap.Enqueue(z, z); break; } }
            var x = heap.Dequeue(); if (done[x]) continue; done[x] = true; seq.Add(x);
            foreach (var y in after[x]) if (--indeg[y] == 0 && !done[y]) heap.Enqueue(y, y);
        }
        return seq;
    }

    public static RenderResult Render(Scene scene, double[] frame, RenderOptions? opt = null)
    {
        opt ??= new RenderOptions();
        double az = opt.Az ?? DEF_AZ, el = opt.El ?? DEF_EL;
        var pr = Prep(scene);
        // the scale and the pivot are fixed for the scene: the island stays put and never zooms as it turns
        var k = opt.K ?? Math.Min((frame[2] - frame[0]) / (pr.FX1 - pr.FX0), (frame[3] - frame[1]) / (pr.FY1 - pr.FY0));
        if (opt.MaxK.HasValue) k = Math.Min(k, opt.MaxK.Value);
        var pivot = new[] { (frame[0] + frame[2]) / 2 - (pr.FX0 + pr.FX1) / 2 * k, (frame[1] + frame[3]) / 2 - (pr.FY0 + pr.FY1) / 2 * k };
        var cam = CamOf(az, el); cam.K = k;
        var pc = Proj(pr.C, cam); cam.Ox = pivot[0] - pc[0]; cam.Oy = pivot[1] - pc[1];
        var V = cam.V;
        bool FaceOn(double[]? nn) => nn == null || Dot(nn, V) > 0.02;

        Node? NodeOf(PrepEntry e)
        {
            var it = e.It; var outp = new List<DrawOp>(); var bb = new[] { 1e9, 1e9, -1e9, -1e9 }; var sp = new List<double[]>();
            double[] Grow(double[] q) { sp.Add(q); if (q[0] < bb[0]) bb[0] = q[0]; if (q[1] < bb[1]) bb[1] = q[1]; if (q[0] > bb[2]) bb[2] = q[0]; if (q[1] > bb[3]) bb[3] = q[1]; return q; }
            SubPath Poly(IList<double[]> pts, bool close = true)
            {
                var xy = new double[pts.Count * 2];
                for (int i = 0; i < pts.Count; i++) { var q = Grow(Proj(pts[i], cam)); xy[2 * i] = q[0]; xy[2 * i + 1] = q[1]; }
                return new SubPath('p', xy, close);
            }
            void SegsInto(DrawOp op, List<double[][]> segs) { foreach (var sg in segs) { var a = Grow(Proj(sg[0], cam)); var b = Grow(Proj(sg[1], cam)); op.Subs.Add(new SubPath('p', new[] { a[0], a[1], b[0], b[1] }, false)); } }
            SubPath DotSub(double[] p, double r) { var q = Grow(Proj(p, cam)); var rr = R1(Math.Max(0.6, r * k)); return new SubPath('c', new[] { q[0], q[1], rr }, true); }
            DrawOp One(string cls, SubPath s) { var op = new DrawOp(cls); op.Subs.Add(s); return op; }

            if (it.K == 'g')
            {
                var subs = new List<Node>();
                foreach (var se in e.Subs!) { var nd = NodeOf(se); if (nd != null) subs.Add(nd); }
                if (subs.Count == 0) return null;
                foreach (var ix in OrderOf(subs, V, false)) { var nd = subs[ix]; outp.AddRange(nd.Out); foreach (var q in nd.Sp) Grow(q); }
                return new Node { E = e, Out = outp, Bb = bb, Sp = sp, Hull = Hull2(sp) };
            }
            if (it.K == 's')
            {
                var vis = e.Faces!.Where(fc => Dot(fc.N, V) > 1e-6).ToList();
                if (vis.Count == 0) return null;
                foreach (var fc in vis) outp.Add(One("f m-" + it.M + " s" + fc.S, Poly(fc.P)));
                var edges = new Dictionary<((long, long, long), (long, long, long)), (double[] a, double[] b, int sides)>(); var order = new List<((long, long, long), (long, long, long))>();
                foreach (var fc in vis)
                {
                    for (int i = 0; i < fc.P.Count; i++)
                    {
                        var a = fc.P[i]; var bq = fc.P[(i + 1) % fc.P.Count]; var ka = Key(a); var kb = Key(bq);
                        var kk = ka.CompareTo(kb) < 0 ? (ka, kb) : (kb, ka);
                        if (!edges.TryGetValue(kk, out var ed)) { ed = (a, bq, 0); order.Add(kk); }
                        if (!fc.Cap) ed.sides++;
                        edges[kk] = ed;
                    }
                }
                var eop = new DrawOp("e");
                foreach (var kk in order)
                {
                    var ed = edges[kk]; if (it.Sm && ed.sides >= 2) continue;
                    var pa = Proj(ed.a, cam); var pb = Proj(ed.b, cam);
                    eop.Subs.Add(new SubPath('p', new[] { pa[0], pa[1], pb[0], pb[1] }, false));
                }
                if (eop.Subs.Count > 0) outp.Add(eop);
            }
            else
            {
                if (!it.Two && !FaceOn(it.N)) return null;
                switch (it.K)
                {
                    case 'd': outp.Add(One("f m-" + it.M + " s" + it.S + (it.L ? " ln" : "") + (it.X.Length > 0 ? " " + it.X : ""), Poly(it.P!))); break;
                    case 'l': outp.Add(One("e" + (it.C.Length > 0 ? " " + it.C : ""), Poly(it.P!, false))); break;
                    case 'L': { var op = new DrawOp("e" + (it.C.Length > 0 ? " " + it.C : "")); SegsInto(op, it.Segs!); outp.Add(op); break; }
                    case 'M': { var op = new DrawOp(it.C); foreach (var pl in it.Polys!) op.Subs.Add(Poly(pl)); outp.Add(op); break; }
                    case 'G': { var op = new DrawOp(it.C); foreach (var p in it.Pts!) { var q = Grow(Proj(p, cam)); op.Subs.Add(new SubPath('h', new[] { q[0], q[1] }, false)); } outp.Add(op); break; }
                    case 'o': outp.Add(One("dot", DotSub(it.Dot!, it.R))); break;
                    case 'C':
                        foreach (var pt in it.Parts!)
                        {
                            if (!FaceOn(pt.N)) continue;
                            if (pt.T == "poly") outp.Add(One(pt.C, Poly(pt.Pts!)));
                            else if (pt.T == "segs") { var op = new DrawOp(pt.C); SegsInto(op, pt.Segs!); outp.Add(op); }
                            else if (pt.T == "dot") outp.Add(One("dot", DotSub(pt.P!, pt.R)));
                        }
                        break;
                }
            }
            return outp.Count > 0 ? new Node { E = e, Out = outp, Bb = bb, Sp = sp, Hull = Hull2(sp) } : null;
        }

        var drawn = new List<Node>();
        foreach (var e in pr.List) { var nd = NodeOf(e); if (nd != null) drawn.Add(nd); }
        var seq = opt.Authored ? Enumerable.Range(0, drawn.Count).ToList() : OrderOf(drawn, V, true);
        var paths = new List<DrawOp>();
        foreach (var ix in seq) paths.AddRange(drawn[ix].Out);

        var home = Proj(scene.Anchor.Home, cam); var unit = scene.Anchor.Unit != null ? Proj(scene.Anchor.Unit, cam) : null; var sh = Proj(scene.Shadow.C, cam);
        var rx = scene.Shadow.Rx * k;
        return new RenderResult
        {
            Paths = paths, K = k, Az = az, El = el, Cam = cam,
            Home = new ScreenPoint(R1(home[0]), R1(home[1])),
            Unit = unit != null ? new UnitPoint(R1(unit[0]), R1(unit[1]), Dot(scene.Anchor.UnitN, V) > 0.08) : null,
            Shadow = new ShadowOval(R1(sh[0]), R1(sh[1]), R1(rx), R1(rx * cam.SE * 0.66)),
        };
    }
}
