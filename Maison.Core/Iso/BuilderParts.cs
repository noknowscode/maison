using static Maison.Core.Iso.IsoMath;

namespace Maison.Core.Iso;

/// <summary>Top edge of a wall face: a gable {Uc, Half, Tan} or a mono slope {Ua, M}.</summary>
internal sealed class TopG { public double? M; public double Ua; public double Uc, Half, Tan; }

internal sealed class CladOpts
{
    public List<double>? Belts; public List<double[]>? Gaps; public List<double[]>? SkirtGaps;
    public bool? Skirt, Corners, CornerA, CornerB;
    public (double Ua, double M)? Base;
    public CladOpts With(Action<CladOpts> f) { var c = (CladOpts)MemberwiseClone(); f(c); return c; }
}

internal sealed class OpeningOpts
{
    public string Tex = "siding"; public string WallMat = ""; public string DoorMat = "";
    public string? Style, Glass, Kind; public bool NoHead, Shutters, Flowerbox;
    public OpeningOpts With(Action<OpeningOpts> f) { var c = (OpeningOpts)MemberwiseClone(); f(c); return c; }
}

internal sealed class Spec { public double Frame, Recess; public string Head = "", Sill = "", Style = ""; public bool Corner; }

internal static partial class Builder
{
    internal const double FH = 17;   // storey height (about 3 m)
    internal const double Z0 = 2.2;  // top of the plinth: walls stand on it
    internal const double TEX = 0.005; // wall texture sits on the wall face, under anything mounted on it

    internal static readonly Dictionary<string, Spec> SPEC = new()
    {
        ["siding"] = new Spec { Frame = 1.3, Recess = 0, Head = "cap", Sill = "trim", Corner = true, Style = "hung" },
        ["brick"] = new Spec { Frame = 0.6, Recess = 1.0, Head = "lintel", Sill = "stone", Corner = false, Style = "hung" },
        ["boards"] = new Spec { Frame = 1.5, Recess = 0, Head = "drip", Sill = "trim", Corner = true, Style = "casement" },
        ["smooth"] = new Spec { Frame = 0.45, Recess = 1.6, Head = "none", Sill = "stone", Corner = false, Style = "pane" },
    };

    internal static string WallMatOf(string tex, string color) => (tex == "brick" ? "b-" : "w-") + color;
    static string LineCls(string color, string tex)
    {
        if (tex == "brick") return color == "plaster" || color == "fog" ? "mortar-d" : "mortar";
        return color == "charcoal" ? "tex-l" : "tex";
    }

    sealed class TopShape { public double R; public Func<double, double> Top = null!; public Func<double, double[]?> Span = null!; }

    static TopShape TopShapeOf(double u0, double u1, double H, TopG? g)
    {
        if (g == null || (g.M.HasValue && Math.Abs(g.M.Value) < 1e-4)) return new TopShape { R = H, Top = _ => H, Span = z => z <= H ? new[] { u0, u1 } : null };
        if (g.M.HasValue)
        {
            double m = g.M.Value, ta = H + (u0 - g.Ua) * m, tb = H + (u1 - g.Ua) * m;
            return new TopShape
            {
                R = Math.Max(ta, tb), Top = u => H + (u - g.Ua) * m,
                Span = z =>
                {
                    if (z <= Math.Min(ta, tb)) return new[] { u0, u1 };
                    var uz = g.Ua + (z - H) / m; var s = m > 0 ? new[] { Math.Max(u0, uz), u1 } : new[] { u0, Math.Min(u1, uz) };
                    return s[1] - s[0] > 0.3 ? s : null;
                },
            };
        }
        var R = H + g.Half * g.Tan;
        return new TopShape
        {
            R = R, Top = u => Math.Min(R, H + (g.Half - Math.Abs(u - g.Uc)) * g.Tan),
            Span = z => { if (z <= H) return new[] { u0, u1 }; var h = g.Half - (z - H) / g.Tan; if (h <= 0.3) return null; return new[] { Math.Max(u0, g.Uc - h), Math.Min(u1, g.Uc + h) }; },
        };
    }

    /// <summary>Cladding on one face: siding, brick, boards or smooth render, with belts, skirt and corner boards.</summary>
    internal static void Clad(Scene sc, WallFace F, double u0, double u1, double z0, double H, TopG? g, string tex, string color, CladOpts? opts)
    {
        opts ??= new CladOpts();
        var wm = WallMatOf(tex, color); var lc = LineCls(color, tex); var dark = color == "charcoal"; var n = F.N; var off = TEX;
        var sh = TopShapeOf(u0, u1, H, g); var R = sh.R; var spanT = sh.Span; var topAt = sh.Top;
        double bm = opts.Base?.M ?? 0, bua = opts.Base?.Ua ?? u0;
        double B(double u) => z0 + (u - bua) * bm;
        var zLo = Math.Min(B(u0), B(u1));
        double[]? span(double z)
        {
            var a = spanT(z); if (a == null) return null;
            if (bm == 0) return z >= z0 ? a : null;
            var uz = bua + (z - z0) / bm; var s = bm > 0 ? new[] { a[0], Math.Min(a[1], uz) } : new[] { Math.Max(a[0], uz), a[1] };
            return s[1] - s[0] > 0.3 ? s : null;
        }
        var skirt = (tex == "siding" || tex == "boards") && opts.Skirt != false; var zs = z0 + (skirt ? 1.4 : 0);
        var segs = new List<double[][]>(); var bands = new List<List<double[]>>(); var strips = new List<List<double[]>>(); var grain = new List<double[]>(); var dk = new List<List<double[]>>(); var lt = new List<List<double[]>>();
        if (tex == "siding")
        {
            for (var z = (bm != 0 ? zLo : zs) + 2.4; z < R - 0.6; z += 2.4)
            {
                var s = span(z); var s2 = span(z - 0.6); if (s == null) continue;
                segs.Add(new[] { F.P(s[0], z, off), F.P(s[1], z, off) });
                if (s2 != null) bands.Add(F.Quad(Math.Max(s[0], s2[0]), Math.Min(s[1], s2[1]), z - 0.6, z, off));
            }
        }
        else if (tex == "brick")
        {
            double c = 1.25, L = 3.4; int row = 0;
            segs.Add(new[] { F.P(u0, B(u0), off), F.P(u1, B(u1), off) });
            for (var zb = zLo; zb < R - 0.3; zb += c, row++)
            {
                var zt = zb + c; var sp = spanT(Math.Min(zt, R - 0.31)); if (sp == null) break;
                if (zt < R - 0.3) { var st = span(zt); if (st != null) segs.Add(new[] { F.P(st[0], zt, off), F.P(st[1], zt, off) }); }
                var o = (row % 2) * L / 2;
                int j = 0;
                for (var u = u0 + o; u < u1; u += L, j++)
                {
                    double jb = Math.Max(zb, B(u)), jt = Math.Min(zt, topAt(u));
                    if (u > u0 + 0.2 && u > sp[0] + 0.2 && u < sp[1] - 0.2 && jt - jb > 0.15) segs.Add(new[] { F.P(u, jb, off), F.P(u, jt, off) });
                    double a = Math.Max(u, sp[0]), bq = Math.Min(u + L, sp[1]);
                    if (bq - a > 1.2 && zt <= topAt(a) && zt <= topAt(bq) && zb >= B(a) && zb >= B(bq))
                    {
                        var hsh = Hash(row + (F.Fk == 'x' ? 91 : 0) + (F.Sg < 0 ? 37 : 0), j);
                        if (hsh < 0.08) dk.Add(F.Quad(a + 0.15, bq - 0.15, zb + 0.12, zt - 0.12, off));
                        else if (hsh > 0.95) lt.Add(F.Quad(a + 0.15, bq - 0.15, zb + 0.12, zt - 0.12, off));
                    }
                }
            }
        }
        else if (tex == "boards")
        {
            var lightFromPlus = Dot(F.U, LIGHT) > 0;
            double zB(double u) => B(u) + (zs - z0);
            for (var ub = u0 + 3; ub < u1 - 1.5; ub += 3.6)
            {
                double b0 = ub - 0.45, b1 = ub + 0.45;
                if (topAt(b0) - zB(b0) < 1 || topAt(b1) - zB(b1) < 1) continue;
                strips.Add(new List<double[]> { F.P(b0, zB(b0), off), F.P(b1, zB(b1), off), F.P(b1, topAt(b1), off), F.P(b0, topAt(b0), off) });
                // the shadow falls on the side away from the light
                double sa = lightFromPlus ? b0 - 0.5 : b1, sbb = lightFromPlus ? b0 : b1 + 0.5;
                bands.Add(new List<double[]> { F.P(sa, zB(sa), off), F.P(sbb, zB(sbb), off), F.P(sbb, topAt(sbb), off), F.P(sa, topAt(sa), off) });
                var ue = lightFromPlus ? b0 : b1;
                segs.Add(new[] { F.P(ue, zB(ue), off), F.P(ue, topAt(ue), off) });
            }
        }
        else if (tex == "smooth")
        {
            var area = (u1 - u0) * (R - z0); var cnt = Math.Min(240, (int)JsRound(area / 5)); var seed = (F.Fk == 'x' ? 7 : 3) + (F.Sg < 0 ? 11 : 0) + JsRound(u0);
            for (int i = 0; i < cnt; i++)
            {
                var g0 = opts.Skirt == false ? zLo + 0.6 : z0 + 3.6; var gu = u0 + 0.6 + Hash(i, seed) * (u1 - u0 - 1.2); var gz = g0 + Hash(seed, i * 1.7) * (R - g0 - 0.6);
                if (gz < topAt(gu) - 0.5 && gz > B(gu) + 0.5) grain.Add(F.P(gu, gz, off));
            }
        }
        sc.Multi(bands, "band", n);
        if (strips.Count > 0) sc.Multi(strips, "f m-" + wm + " s" + F.Shade(-1), n);
        sc.Segs(segs, lc, n);
        sc.Multi(dk, "brickdk", n); sc.Multi(lt, "bricklt", n);
        sc.Grain(grain, dark ? "stip-l" : "stip", n);
        bool corner = SPEC[tex].Corner && opts.Corners != false, ca = corner && opts.CornerA != false, cb = corner && opts.CornerB != false;
        // belts run between the corner boards and around anything that stands proud of the wall
        var cuts = new List<double[]> { new[] { -1e9, ca ? u0 + 1.6 : u0 }, new[] { cb ? u1 - 1.6 : u1, 1e9 } };
        if (opts.Gaps != null) cuts.AddRange(opts.Gaps);
        cuts = cuts.OrderBy(p => p[0]).ToList();
        var runs = new List<double[]>(); var at = -1e9;
        foreach (var ct in cuts) { if (ct[0] > at) runs.Add(new[] { at, ct[0] }); at = Math.Max(at, ct[1]); }
        foreach (var zf in opts.Belts ?? new List<double>())
        {
            if (zf - 0.6 < z0 || zf + 0.6 > R) continue;
            if (tex == "smooth") { var sp2 = span(zf); if (sp2 != null) sc.Segs(new List<double[][]> { new[] { F.P(sp2[0], zf, off), F.P(sp2[1], zf, off) } }, lc, n); continue; }
            foreach (var r in runs)
            {
                double ra = Math.Max(u0, r[0]), rb = Math.Min(u1, r[1]); if (rb - ra < 0.8) continue;
                sc.Solid(F.Box(ra, rb, zf - 0.6, zf + 0.6, 0, 0.45), tex == "brick" ? "stone" : "trim");
            }
        }
        if (skirt)
        {
            var sk = (opts.SkirtGaps ?? new List<double[]>()).OrderBy(p => p[0]).ToList(); var sa = u0;
            sk.Add(new[] { u1, u1 });
            foreach (var gp in sk) { var sb = Math.Min(u1, gp[0]); if (sb - sa > 0.8) sc.Solid(F.Box(sa, sb, z0, z0 + 1.4, 0, 0.35), "trim"); sa = Math.Max(sa, gp[1]); }
        }
        else if (tex == "smooth" && opts.Skirt != false)
        {
            sc.Multi(new List<List<double[]>> { F.Quad(u0, u1, z0, Math.Min(z0 + 3.2, R), off) }, "band", n);
            sc.Segs(new List<double[][]> { new[] { F.P(u0, Math.Min(z0 + 3.2, R), off), F.P(u1, Math.Min(z0 + 3.2, R), off) } }, lc, n);
        }
        if (ca) sc.Decal(F.Quad(u0, u0 + 1.6, zs, Math.Min(topAt(u0), topAt(u0 + 1.6)) - 0.3, 0.12), "trim", F.Shade(-1));
        if (cb) sc.Decal(F.Quad(u1 - 1.6, u1, zs, Math.Min(topAt(u1 - 1.6), topAt(u1)) - 0.3, 0.12), "trim", F.Shade(-1));
    }

    /// <summary>Windows and doors, detailed by material. Style: hung, casement, grid, picture, tall or pane.</summary>
    internal static void Opening(Scene sc, WallFace F, double u0, double u1, double z0, double z1, OpeningOpts o)
    {
        var spec = SPEC[o.Tex]; double d = spec.Recess, fw = spec.Frame, w = u1 - u0, h = z1 - z0;
        var glass = o.Glass ?? "glass"; var kind = o.Kind ?? "window"; var style = o.Style ?? spec.Style; var n = F.N; var head = o.NoHead ? "none" : spec.Head;
        // the casing stops where a stone lintel or sill takes over
        if (fw > 0.5 && !o.NoHead)
        {
            double cz0 = kind == "door" || spec.Sill == "stone" ? z0 : z0 - fw * 0.6, cz1 = head == "lintel" ? z1 : z1 + fw;
            sc.Decal(F.Quad(u0 - fw, u1 + fw, cz0, cz1, 0.08), "trim", F.Shade(-1));
        }
        var parts = new List<Part>();
        double[] At(double uu, double zz) => F.P(uu, zz, 0.14);
        void PolyPart(List<double[]> pts, string c, double[]? nn = null) => parts.Add(new Part { T = "poly", Pts = pts, C = c, N = nn });
        if (kind == "door")
        {
            PolyPart(F.Quad(u0, u1, z0, z1, 0.1), "f m-" + o.DoorMat + " s" + F.Shade(0) + " ln");
            PolyPart(F.Quad(u0 + 1.4, u1 - 1.4, z0 + h * 0.62, z1 - 1.4, 0.12), "f m-" + glass + " s0 ln glass");
            PolyPart(F.Quad(u0 + 1.4, u1 - 1.4, z0 + 2.2, z0 + h * 0.5, 0.12), "f m-" + o.DoorMat + " s" + F.Shade(1) + " ln");
            parts.Add(new Part { T = "dot", P = F.P(u1 - 1.3, z0 + h * 0.48, 0.2), R = 0.42 });
        }
        else
        {
            PolyPart(F.Quad(u0, u1, z0, z1, 0.1), "f m-" + glass + " s" + F.GlassShade() + " ln glass");
            var m = new List<double[][]>();
            if (style == "hung" || style == "tall") { var zz = z0 + h * (style == "tall" ? 0.74 : 0.52); m.Add(new[] { At(u0, zz), At(u1, zz) }); }
            if (style == "casement" || style == "grid" || style == "tall") m.Add(new[] { At(u0 + w / 2, z0), At(u0 + w / 2, style == "tall" ? z0 + h * 0.74 : z1) });
            if (style == "grid") m.Add(new[] { At(u0, z0 + h / 2), At(u1, z0 + h / 2) });
            if (style == "picture") { m.Add(new[] { At(u0 + w / 3, z0), At(u0 + w / 3, z1) }); m.Add(new[] { At(u0 + 2 * w / 3, z0), At(u0 + 2 * w / 3, z1) }); }
            if (m.Count > 0) parts.Add(new Part { T = "segs", Segs = m, C = "e mull" });
            if (glass == "glass")
            {
                double gw = Math.Min(w * 0.34, 3.2), gh = Math.Min(h * 0.5, 4.4), ga = u0 + w * 0.16, gb = z1 - h * 0.12;
                var gp = new[] { P2(ga, gb), P2(ga + gw * 0.35, gb), P2(ga + gw * 0.35 - gw * 0.5, gb - gh), P2(ga - gw * 0.5, gb - gh) };
                PolyPart(gp.Select(q => F.P(Math.Max(u0, Math.Min(u1, q[0])), Math.Max(z0, Math.Min(z1, q[1])), 0.16)).ToList(), "glint");
            }
        }
        // a deep wall shows its jambs, sill and head inside the opening; each shows only when it faces you
        if (d > 0)
        {
            var wm = o.WallMat; var un = F.U; var nu = new[] { -un[0], -un[1], -un[2] };
            PolyPart(new List<double[]> { F.P(u0, z0, 0.11), F.P(u0, z0, -d), F.P(u0, z1, -d), F.P(u0, z1, 0.11) }, "f m-" + wm + " s" + ShadeOf(un), un);
            PolyPart(new List<double[]> { F.P(u1, z0, 0.11), F.P(u1, z0, -d), F.P(u1, z1, -d), F.P(u1, z1, 0.11) }, "f m-" + wm + " s" + ShadeOf(nu), nu);
            if (kind != "door") PolyPart(new List<double[]> { F.P(u0, z0, 0.11), F.P(u1, z0, 0.11), F.P(u1, z0, -d), F.P(u0, z0, -d) }, "f m-" + wm + " s0", new double[] { 0, 0, 1 });
            parts.Add(new Part { T = "segs", Segs = new List<double[][]> { new[] { F.P(u0, z1, 0.12), F.P(u1, z1, 0.12) } }, C = "e" });
        }
        sc.Comp(parts, n, F.Quad(u0, u1, z0, z1, 0.1));
        if (head == "lintel") sc.Solid(F.Box(u0 - 1.1, u1 + 1.1, z1, z1 + 1.5, 0, 0.5), "stone");
        else if (head == "cap") sc.Solid(F.Box(u0 - fw - 0.3, u1 + fw + 0.3, z1 + fw, z1 + fw + 0.55, 0, 0.7), "trim");
        else if (head == "drip") sc.Solid(F.Box(u0 - fw - 0.4, u1 + fw + 0.4, z1 + fw, z1 + fw + 0.8, 0, 0.9), "trim");
        if (kind != "door")
        {
            if (spec.Sill == "stone") sc.Solid(F.Box(u0 - 0.8, u1 + 0.8, z0 - 0.9, z0, 0, 0.9), "stone");
            else sc.Solid(F.Box(u0 - fw - 0.4, u1 + fw + 0.4, z0 - fw * 0.6 - 0.6, z0 - fw * 0.6, 0, 0.9), "trim");
        }
        if (o.Shutters && kind != "door")
        {
            foreach (var r in new[] { new[] { u0 - fw - 3.2, u0 - fw - 0.3 }, new[] { u1 + fw + 0.3, u1 + fw + 3.2 } })
            {
                sc.Decal(F.Quad(r[0], r[1], z0, z1, 0.14), o.DoorMat, F.Shade(0));
                sc.Segs(new List<double[][]> { new[] { F.P(r[0], z0 + h * 0.5, 0.18), F.P(r[1], z0 + h * 0.5, 0.18) } }, "mull", n);
            }
        }
        if (o.Flowerbox && kind != "door")
        {
            sc.Solid(F.Box(u0 - 0.6, u1 + 0.6, z0 - 3.2, z0 - 1.1, 0.9, 2.6), "wood");
            sc.Solid(F.Box(u0 - 0.2, u1 + 0.2, z0 - 1.1, z0 + 0.4, 1.2, 2.3), "leaf");
        }
    }

    static double[] Chord(List<double[]> poly, double z)
    {
        var xs = new List<double>();
        for (int i = 0; i < poly.Count; i++) { var a = poly[i]; var b = poly[(i + 1) % poly.Count]; if ((a[1] - z) * (b[1] - z) <= 0 && a[1] != b[1]) xs.Add(a[0] + (b[0] - a[0]) * (z - a[1]) / (b[1] - a[1])); }
        return new[] { xs.Min(), xs.Max() };
    }

    /// <summary>A rainwater pipe down a wall face: standing off the wall by a, a kick-out at the foot, a splash block.</summary>
    internal static void PipeDown(Scene sc, WallFace F, double u, double ztop, double a = 0.55)
    {
        sc.Solid(F.Box(u - 0.7, u + 0.7, 1.6, ztop, a, a + 1.4), "metal");
        sc.Solid(F.Box(u - 0.7, u + 0.7, 0.4, 1.6, a, 3.9), "metal");
        var sb = F.Box(u - 1.4, u + 1.4, 0, 0.6, 3.9, 7.7);
        var xs = sb.SelectMany(f => f.P).Select(q => q[0]).ToList(); var ys = sb.SelectMany(f => f.P).Select(q => q[1]).ToList();
        sc.Solid(sb, "stone");
        sc.Ground.Add(new Rect2(xs.Min(), ys.Min(), xs.Max(), ys.Max()));
    }
    /// <summary>A downspout from a gutter whose underside is at zg: a gooseneck reaching out under it, then the pipe.</summary>
    internal static void Downspout(Scene sc, WallFace F, double u, double zg, double reach, double a = 0.55)
    {
        sc.Solid(F.Box(u - 0.7, u + 0.7, zg - 1, zg, a, Math.Max(a + 1.4, reach)), "metal");
        PipeDown(sc, F, u, zg - 1, a);
    }
    static void Vent(Scene sc, WallFace F, double gc, double vz, double vr)
    {
        var oct = Ngon(gc, vz, vr, 8, Math.PI / 8);
        sc.Decal(oct.Select(q => F.P(q[0], q[1], 0.1)).ToList(), "trim", F.Shade(-1), true, "", F.N);
        sc.Segs(new[] { -0.5, 0, 0.5 }.Select(t => { var zz = vz + t * vr; var xs = Chord(oct, zz); return new[] { F.P(xs[0], zz, 0.12), F.P(xs[1], zz, 0.12) }; }).ToList(), "mull", F.N);
    }
    /// <summary>A vertical prism over a convex plan, its top on the plane z = f(x, y), t thick: one slope of a hip roof.</summary>
    static List<Face3> SlabOver(List<double[]> plan, Func<double, double, double> f, double t)
    {
        var top = plan.Select(q => P3(q[0], q[1], f(q[0], q[1]))).ToList();
        var bot = top.Select(q => P3(q[0], q[1], q[2] - t)).ToList();
        var rev = bot.ToList(); rev.Reverse();
        var fs = new List<Face3> { new(top, true), new(rev, true) };
        for (int i = 0; i < plan.Count; i++) { int j = (i + 1) % plan.Count; fs.Add(new(new List<double[]> { bot[i], bot[j], top[j], top[i] }, false)); }
        return fs;
    }
    static List<double[]> ClipX(List<double[]> poly, double xmax)
    {
        var o = new List<double[]>();
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count]; bool ia = a[0] <= xmax + 1e-9, ib = b[0] <= xmax + 1e-9;
            if (ia) o.Add(a);
            if (ia != ib) { var t = (xmax - a[0]) / (b[0] - a[0]); o.Add(P2(xmax, a[1] + (b[1] - a[1]) * t)); }
        }
        return o;
    }
}
