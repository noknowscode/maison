using static Hearth.Core.Iso.IsoMath;

namespace Hearth.Core.Iso;

internal sealed class Look { public string Tex = "siding"; public string Color = "plaster"; }

internal static partial class Builder
{
    /// <summary>A small cross-gable roof (dormer or porch) whose back lies on the main front slope.</summary>
    static void WedgeRoof(Scene sc, MassApi api, double L, double Rr, double x, double yf, double zw, double zr, string mat)
    {
        double yw = api.YOf(zw), yr = api.YOf(zr);
        sc.Solid(Faces(new[]
        {
            new List<double[]> { P3(L, yf, zw), P3(x, yf, zr), P3(Rr, yf, zw) },
            new List<double[]> { P3(L, yf, zw), P3(x, yf, zr), P3(x, yr, zr), P3(L, yw, zw) },
            new List<double[]> { P3(Rr, yf, zw), P3(x, yf, zr), P3(x, yr, zr), P3(Rr, yw, zw) },
            new List<double[]> { P3(L, yw, zw), P3(x, yr, zr), P3(Rr, yw, zw) },
            new List<double[]> { P3(L, yf, zw), P3(Rr, yf, zw), P3(Rr, yw, zw), P3(L, yw, zw) },
        }), mat);
    }
    static void Dormer(Scene sc, MassApi api, double x, double yd, string wallMat, string roofMat, string doorMat, string tex, string? lod)
    {
        double w = 8, zs = api.FrontZ(yd), zr = Math.Min(zs + 10.8, api.RidgeTop - 1.5), zw = Math.Min(zs + 7, zr - 2.6), ywall = api.YOf(zw);
        sc.Solid(Prism('x', new[] { P2(yd, zs), P2(yd, zw), P2(ywall, zw) }, x - w / 2, x + w / 2), wallMat);
        WedgeRoof(sc, api, x - w / 2 - 0.9, x + w / 2 + 0.9, x, yd + 0.9, zw, zr, roofMat);
        var F = new WallFace('y', yd + 0.9, 1);
        sc.Decal(new List<double[]> { F.P(x - w / 2 + 0.6, zw + 0.3, 0.02), F.P(x, zr - 0.8, 0.02), F.P(x + w / 2 - 0.6, zw + 0.3, 0.02) }, wallMat, F.Shade(-1), true, "", F.N);
        if (lod != "thumb") Opening(sc, new WallFace('y', yd, 1), x - 2.6, x + 2.6, zs + 1.8, zw - 1.1, new OpeningOpts { Tex = tex == "brick" ? "siding" : tex, WallMat = wallMat, DoorMat = doorMat, Style = "grid", NoHead = true });
    }

    // Chimneys are built like the house: the same wall, its texture on every face, flashing where they meet the roof.
    static string CapMatOf(string tex) => tex == "siding" || tex == "boards" ? "metal" : "stone";
    static void CladBox(Scene sc, double x0, double y0, double z0, double x1, double y1, double z1, Look look, string[]? sides = null)
    {
        var all = new Dictionary<string, (WallFace F, double A, double B)>
        {
            ["back"] = (new WallFace('y', y0, -1), x0, x1), ["left"] = (new WallFace('x', x0, -1), y0, y1),
            ["front"] = (new WallFace('y', y1, 1), x0, x1), ["right"] = (new WallFace('x', x1, 1), y0, y1),
        };
        foreach (var k in sides ?? new[] { "back", "left", "front", "right" }) { var f = all[k]; Clad(sc, f.F, f.A, f.B, z0, z1, null, look.Tex, look.Color, new CladOpts { Skirt = false, Corners = false }); }
    }
    /// <summary>On the back slope: its foot follows the roof surface. Returns the top centre (for the beacon).</summary>
    static double[] ChimneyBack(Scene sc, MassApi api, double x, double wdt, string? lod, Look look)
    {
        double ya = api.Yc - api.Hd * 0.6, yb = api.Yc - api.Hd * 0.28, top = api.RidgeTop + 7.5; var zs = api.BackZ; var wm = WallMatOf(look.Tex, look.Color);
        if (api.Hip != null) { var inset = yb - api.Hip.B0 + 0.6; x = Math.Min(Math.Max(x, api.Hip.A0 + inset), api.Hip.A1 - inset - wdt); }
        sc.Solid(Prism('x', new[] { P2(ya, zs(ya)), P2(yb, zs(yb)), P2(yb, top), P2(ya, top) }, x, x + wdt), wm);
        if (lod != "thumb")
        {
            var m = (zs(yb) - zs(ya)) / (yb - ya);
            WallFace Fb = new('y', ya, -1), Fl = new('x', x, -1), Ff = new('y', yb, 1), Fr = new('x', x + wdt, 1);
            Clad(sc, Fb, x, x + wdt, zs(ya), top, null, look.Tex, look.Color, new CladOpts { Skirt = false, Corners = false });
            Clad(sc, Fl, ya, yb, zs(ya), top, null, look.Tex, look.Color, new CladOpts { Skirt = false, Corners = false, Base = (ya, m) });
            Clad(sc, Ff, x, x + wdt, zs(yb), top, null, look.Tex, look.Color, new CladOpts { Skirt = false, Corners = false });
            Clad(sc, Fr, ya, yb, zs(ya), top, null, look.Tex, look.Color, new CladOpts { Skirt = false, Corners = false, Base = (ya, m) });
            // step flashing up the sides, an apron below and a back flashing above
            sc.Decal(Fb.Quad(x, x + wdt, zs(ya), zs(ya) + 0.7, 0.03), "metal", Fb.Shade(0));
            sc.Decal(Ff.Quad(x, x + wdt, zs(yb) + 0.05, zs(yb) + 0.75, 0.03), "metal", Ff.Shade(0));
            foreach (var F in new[] { Fl, Fr }) { var q = new Poly(new[] { F.P(ya, zs(ya), 0.03), F.P(yb, zs(yb), 0.03), F.P(yb, zs(yb) + 0.7, 0.03), F.P(ya, zs(ya) + 0.7, 0.03) }) { N = F.N }; sc.Decal(q, "metal", F.Shade(0)); }
        }
        sc.Solid(Box(x - 0.8, ya - 0.8, top, x + wdt + 0.8, yb + 0.8, top + 1.2), CapMatOf(look.Tex));
        sc.Solid(Prism('z', Ngon(x + wdt / 2, (ya + yb) / 2, 1.1, 10), top + 1.2, top + 3.9), "metal", true);
        return P3(x + wdt / 2, (ya + yb) / 2, top + 3.9);
    }
    /// <summary>Against the gable wall: a footing, the firebox, a sloped shoulder, the stack, a cap and two pots.</summary>
    static double[] ChimneyGableEnd(Scene sc, double X, double H, double R, string? lod, Look look)
    {
        double y0 = -4.8, y1 = 4.8, d = 4.4, top = R + 5; var wm = WallMatOf(look.Tex, look.Color);
        sc.Solid(Box(X, y0, 0, X + d, y1, Z0), "stone");
        sc.Solid(Box(X, y0, Z0, X + d, y1, H - 2), wm);
        sc.Solid(Loft(RectRing(X, y0, X + d, y1), H - 2, RectRing(X, -3.1, X + 3.1, 3.1), H + 2.4), wm);
        sc.Solid(Box(X, -3.1, H + 2.4, X + 3.1, 3.1, top), wm);
        if (lod != "thumb")
        {
            CladBox(sc, X, y0, Z0, X + d, y1, H - 2, look, new[] { "back", "front", "right" });
            CladBox(sc, X, -3.1, H + 2.4, X + 3.1, 3.1, top, look, new[] { "back", "front", "right" });
        }
        sc.Solid(Box(X - 0.6, -3.7, top, X + 3.7, 3.7, top + 1.2), CapMatOf(look.Tex));
        sc.Solid(Prism('z', Ngon(X + 1.5, -1.3, 0.8, 10), top + 1.2, top + 3.6), "paint", true);
        sc.Solid(Prism('z', Ngon(X + 1.5, 1.4, 0.8, 10), top + 1.2, top + 3.2), "paint", true);
        return P3(X + 1.5, 0, top + 3.6);
    }
    /// <summary>On a flat roof: a short stack on the membrane.</summary>
    static double[] ChimneyFlat(Scene sc, double x0, double y0, double z0, string? lod, Look look)
    {
        double x1 = x0 + 6, y1 = y0 + 6, z1 = z0 + 6.8;
        sc.Solid(Box(x0, y0, z0, x1, y1, z1), WallMatOf(look.Tex, look.Color));
        if (lod != "thumb")
        {
            CladBox(sc, x0, y0, z0, x1, y1, z1, look);
            foreach (var f in new[] { (new WallFace('y', y0, -1), x0, x1), (new WallFace('x', x0, -1), y0, y1), (new WallFace('y', y1, 1), x0, x1), (new WallFace('x', x1, 1), y0, y1) })
                sc.Decal(f.Item1.Quad(f.Item2, f.Item3, z0, z0 + 0.7, 0.03), "metal", f.Item1.Shade(0));
        }
        sc.Solid(Box(x0 - 0.6, y0 - 0.6, z1, x1 + 0.6, y1 + 0.6, z1 + 1), CapMatOf(look.Tex));
        sc.Solid(Prism('z', Ngon((x0 + x1) / 2, (y0 + y1) / 2, 1.0, 10), z1 + 1, z1 + 3.4), "metal", true);
        return P3((x0 + x1) / 2, (y0 + y1) / 2, z1 + 3.4);
    }

    /// <summary>Panels on rails above a slope; zf gives the roof surface along the slope's fall line.</summary>
    static double[] SolarOn(Scene sc, char axis, Func<double, double> zf, double along0, double along1, double fall0, double fall1, double[] nrm)
    {
        double[] Pt(double a, double f, double z) => axis == 'y' ? P3(a, f, z) : P3(f, a, z);
        var prof = new[] { P2(fall0, zf(fall0) + 0.5), P2(fall1, zf(fall1) + 0.5), P2(fall1, zf(fall1) + 1.3), P2(fall0, zf(fall0) + 1.3) };
        sc.Solid(Prism(axis == 'y' ? 'x' : 'y', prof, along0, along1), "solar");
        var segs = new List<double[][]>(); var n = Math.Max(2, (int)JsRound((along1 - along0) / 5));
        for (int i = 1; i < n; i++) { var a = along0 + (along1 - along0) * i / n; segs.Add(new[] { Pt(a, fall0, zf(fall0) + 1.32), Pt(a, fall1, zf(fall1) + 1.32) }); }
        var fm = (fall0 + fall1) / 2; segs.Add(new[] { Pt(along0, fm, zf(fm) + 1.32), Pt(along1, fm, zf(fm) + 1.32) });
        sc.Segs(segs, "lite", nrm);
        return Pt((along0 + along1) / 2, fm, zf(fm) + 1.32);
    }
    static double[] SolarSlope(Scene sc, MassApi api, double xa, double xb, double ya, double yb)
    {
        var a = Math.Atan(api.Tan);
        return SolarOn(sc, 'y', api.FrontZ, xa, xb, ya, yb, new[] { 0, Math.Sin(a), Math.Cos(a) });
    }
    static double[] SolarFlat(Scene sc, double x0, double x1, double y0, double y1, double z0)
    {
        // racked panels on ballast frames
        int rows = 2; var depth = (y1 - y0) / rows;
        for (int r = 0; r < rows; r++)
        {
            double ya = y0 + r * depth + 1, yb = ya + depth * 0.62;
            sc.Solid(Box(x0, ya - 0.4, z0, x1, yb + 0.4, z0 + 0.5), "metal");
            sc.Solid(Prism('x', new[] { P2(ya, z0 + 0.5), P2(yb, z0 + 0.5), P2(yb, z0 + 1.2), P2(ya, z0 + 3.6) }, x0, x1), "solar");
            var tn = Norm(new[] { 0, 2.4, yb - ya });
            sc.Segs(new List<double[][]> { new[] { P3(x0 + (x1 - x0) / 3, yb, z0 + 1.22), P3(x0 + (x1 - x0) / 3, ya, z0 + 3.62) }, new[] { P3(x0 + 2 * (x1 - x0) / 3, yb, z0 + 1.22), P3(x0 + 2 * (x1 - x0) / 3, ya, z0 + 3.62) } }, "lite", tn);
        }
        return P3((x0 + x1) / 2, (y0 + y1) / 2, z0 + 3.6);
    }

    /// <summary>A railing: balusters between a bottom and a top rail, posts at the ends unless something else is there.</summary>
    static void Railing(Scene sc, double[][] pts, double zBase, double zTop, string mat, double step, bool postA = true, bool postB = true)
    {
        var a = pts[0]; var b = pts[1]; var horiz = Math.Abs(a[1] - b[1]) < 1e-6;
        double len = Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1])), dx = (b[0] - a[0]) / len, dy = (b[1] - a[1]) / len;
        double ia = postA ? 0.45 : 0, ib = postB ? 0.45 : 0;
        var ra = P2(a[0] + dx * ia, a[1] + dy * ia); var rb = P2(b[0] - dx * ib, b[1] - dy * ib);
        List<Face3> Bar(double z0, double z1, double hw) => horiz ? Box(Math.Min(ra[0], rb[0]), a[1] - hw, z0, Math.Max(ra[0], rb[0]), a[1] + hw, z1) : Box(a[0] - hw, Math.Min(ra[1], rb[1]), z0, a[0] + hw, Math.Max(ra[1], rb[1]), z1);
        sc.Group(() =>
        {
            var n = Math.Max(1, (int)JsRound(len / (step == 0 ? 1.6 : step))); var segs = new List<double[][]>();
            // balusters run into both rails, which cover their ends from every side
            for (int i = 1; i < n; i++) { var t = (double)i / n; double x = a[0] + (b[0] - a[0]) * t, y = a[1] + (b[1] - a[1]) * t; segs.Add(new[] { P3(x, y, zBase + 0.25), P3(x, y, zTop - 0.4) }); }
            sc.Segs(segs, "rail");
            sc.Solid(Bar(zBase, zBase + 0.55, 0.3), mat);
            sc.Solid(Bar(zTop - 0.8, zTop, 0.35), mat);
            if (postA) sc.Solid(Box(a[0] - 0.45, a[1] - 0.45, zBase, a[0] + 0.45, a[1] + 0.45, zTop), mat);
            if (postB) sc.Solid(Box(b[0] - 0.45, b[1] - 0.45, zBase, b[0] + 0.45, b[1] + 0.45, zTop), mat);
        });
    }

    internal sealed class PoolBox { public double Xa, Xb, Ya, Yb; }

    /// <summary>An in-ground pool: water below the lawn, the tiled walls that face you, a stone coping, a ladder, the pump pad.</summary>
    static void DrawPool(Scene sc, PoolBox P, bool thumb)
    {
        double cw = 1.4, zw = -1.6, ia = P.Xa + cw, ib = P.Xb - cw, ja = P.Ya + cw, jb = P.Yb - cw;
        sc.Decal(new List<double[]> { P3(ia, ja, zw), P3(ib, ja, zw), P3(ib, jb, zw), P3(ia, jb, zw) }, "water", 0, true, "", new double[] { 0, 0, 1 });
        if (!thumb)
        {
            // light on the water: two slim slants, filled so they need no outline
            var gl = new List<List<double[]>>();
            foreach (var r in new[] { new[] { 0.24, 0.34, 0.3 }, new[] { 0.56, 0.6, 0.22 } })
            {
                double x = ia + (ib - ia) * r[0], y = ja + (jb - ja) * r[1], l = (ib - ia) * r[2] / 2;
                gl.Add(new Poly(new[] { P3(x - l, y, zw + TEX), P3(x + l, y, zw + TEX), P3(x + l + 1.2, y + 1.1, zw + TEX), P3(x - l + 1.2, y + 1.1, zw + TEX) }) { N = new double[] { 0, 0, 1 } });
            }
            sc.Multi(gl, "glint", new double[] { 0, 0, 1 });
        }
        // the walls, each seen from inside the basin, with a darker waterline band
        foreach (var w in new[] { (P2(ia, ja), P2(ib, ja), new double[] { 0, 1, 0 }), (P2(ib, jb), P2(ia, jb), new double[] { 0, -1, 0 }), (P2(ia, jb), P2(ia, ja), new double[] { 1, 0, 0 }), (P2(ib, ja), P2(ib, jb), new double[] { -1, 0, 0 }) })
        {
            var (a, b, n) = w; var o = 0.02;
            sc.Decal(new Poly(new[] { P3(a[0], a[1], zw), P3(b[0], b[1], zw), P3(b[0], b[1], 0), P3(a[0], a[1], 0) }) { N = n }, "pooltile", ShadeOf(n));
            if (!thumb) sc.Decal(new Poly(new[] { P3(a[0] + n[0] * o, a[1] + n[1] * o, -0.6), P3(b[0] + n[0] * o, b[1] + n[1] * o, -0.6), P3(b[0] + n[0] * o, b[1] + n[1] * o, 0), P3(a[0] + n[0] * o, a[1] + n[1] * o, 0) }) { N = n }, "pooltile", Math.Min(3, ShadeOf(n) + 1), false);
        }
        sc.Solid(Box(P.Xa, P.Ya, 0, P.Xb, ja, 0.5), "stone");
        sc.Solid(Box(P.Xa, ja, 0, ia, jb, 0.5), "stone");
        sc.Solid(Box(P.Xa, jb, 0, P.Xb, P.Yb, 0.5), "stone");
        if (thumb) { sc.Solid(Box(ib, ja, 0, P.Xb, jb, 0.5), "stone"); return; }
        // the ladder's handrails rise from the water and come down on the coping
        sc.Group(() =>
        {
            sc.Solid(Box(ib, ja, 0, P.Xb, jb, 0.5), "stone");
            foreach (var y in new[] { jb - 5.2, jb - 3.4 })
            {
                sc.Line(new List<double[]> { P3(ib - 0.9, y, zw), P3(ib - 0.9, y, 2.4), P3(ib + 0.7, y, 2.4), P3(ib + 0.7, y, 0.5) }, "rail");
                sc.DotAt(P3(ib + 0.7, y, 0.5), 0.22); sc.DotAt(P3(ib - 0.9, y, zw), 0.22);
            }
        });
        // the pump and filter on a pad beside it, piped through the coping
        double pm = (P.Ya + P.Yb) / 2, px = P.Xb + 3;
        sc.Solid(Box(px, pm - 3.4, 0, px + 7.4, pm + 3.4, 0.6), "stone");
        sc.Solid(Prism('z', Ngon(px + 2.2, pm - 0.6, 1.6, 12), 0.6, 6.2), "metal", true);
        sc.Solid(Prism('z', Ngon(px + 2.2, pm - 0.6, 0.6, 10), 6.2, 7.2), "metal", true);
        sc.Solid(Box(px + 4.4, pm - 0.6, 0.6, px + 6.8, pm + 2.4, 2.8), "metal");
        sc.Solid(Box(P.Xb, pm + 1.3, 0, px, pm + 1.9, 0.5), "metal");
    }

    // yard
    static void Conifer(Scene sc, double x, double y, double s) => sc.Group(() =>
    {
        sc.Solid(Prism('z', Ngon(x, y, 1.6 * s, 8), 0, 8 * s), "wood", true);
        sc.Solid(Loft(Ngon(x, y, 8.5 * s, 7, 0.1), 6 * s, Ngon(x, y, 6 * s, 7, 0.1), 18 * s), "foliage");
        sc.Solid(Loft(Ngon(x, y, 6 * s, 7, 0.1), 18 * s, Ngon(x, y, 1.2 * s, 7, 0.1), 29 * s), "foliage");
    });
    static void RoundTree(Scene sc, double x, double y, double s) => sc.Group(() =>
    {
        sc.Solid(Prism('z', Ngon(x, y, 1.6 * s, 8), 0, 10 * s), "wood", true);
        sc.Solid(Loft(Ngon(x, y, 5 * s, 8, 0.2), 8 * s, Ngon(x, y, 9 * s, 8, 0.2), 14 * s), "leaf");
        sc.Solid(Loft(Ngon(x, y, 9 * s, 8, 0.2), 14 * s, Ngon(x, y, 8.5 * s, 8, 0.2), 20 * s), "leaf");
        sc.Solid(Loft(Ngon(x, y, 8.5 * s, 8, 0.2), 20 * s, Ngon(x, y, 3.5 * s, 8, 0.2), 26 * s), "leaf");
    });
    static void MailboxPost(Scene sc, double x, double y)
    {
        sc.Solid(Box(x - 0.8, y - 0.8, 0, x + 0.8, y + 0.8, 12.6), "wood");
        sc.Solid(Prism('y', new[] { P2(x - 2.9, 12.6), P2(x + 2.9, 12.6), P2(x + 2.9, 16), P2(x + 2.1, 17.7), P2(x, 18.4), P2(x - 2.1, 17.7), P2(x - 2.9, 16) }, y - 4.5, y + 4.5), "metal");
        sc.Solid(Box(x + 2.9, y - 1.2, 15, x + 3.6, y - 0.4, 21.5), "paint");
        sc.Solid(Box(x + 2.9, y - 0.4, 18.4, x + 3.6, y + 3, 21.5), "paint");
    }
    static void WallBox(Scene sc, double x, double Y, double z)
    {
        sc.Solid(Box(x - 1.6, Y, z, x + 1.6, Y + 1.4, z + 2.6), "metal");
        sc.Line(new List<double[]> { P3(x - 1.6, Y + 1.42, z + 1.9), P3(x + 1.6, Y + 1.42, z + 1.9) }, "", new double[] { 0, 1, 0 });
    }
    /// <summary>Treads from grade to the sill, clear of the plinth.</summary>
    static void Steps(Scene sc, double x, double Y, double w, int n)
    {
        for (int i = 0; i < n; i++) sc.Solid(Box(x - w / 2 - i * 0.3, Y + 0.5 + i * 2.6, 0, x + w / 2 + i * 0.3, Y + 0.5 + (i + 1) * 2.6, Z0 * (n - i) / n), "stone");
    }
    static double StepsEnd(double Y, int n) => Y + 0.5 + n * 2.6;
}
