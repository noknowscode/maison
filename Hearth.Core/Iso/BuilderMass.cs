using static Hearth.Core.Iso.IsoMath;

namespace Hearth.Core.Iso;

internal sealed class FaceSet { public bool Front = true, Back = true, Left = true, Right = true; }
internal sealed class Faces4 { public WallFace Front = null!, Back = null!, Left = null!, Right = null!; }

/// <summary>Options for one rectangular mass (builder.js mass(sc, o)). Nullable members mirror JS `undefined`.
/// A few options builder.js supports are never set by any home type; they stay for parity.</summary>
#pragma warning disable CS0649
internal sealed class MassOpts
{
    public double X0, X1, Y0, Y1; public double? H; public int Floors = 1; public string? Ridge; public double? Pitch, Ov, Ox;
    public string? Lod; public string Tex = "siding"; public string Color = "plaster"; public bool ShareLeft, ShareRight; public string Roof = "gable";
    public FaceSet? Faces; public double[]? NotchRight; public string? Plinth; public bool? Belt; public double LeftFrom; public double? SlabUnder;
    public bool DoorNoHead; public double DoorHalf; public List<double[]>? FrontSkirtGaps; public int DoorCol = -1; public double? DoorU; public double[]? ColsAt;
    public int Cols; public bool? Skirt; public List<double[]>? FrontGaps, RightSkirtGaps; public bool? Corners; public Action<Faces4, double>? Overlay;
    public double WinW, WinH; public string DoorMat = ""; public string? Style; public double[]? RightAt;
    public Func<int, int, bool>? SkipWin, SkipBack; public Func<int, int, double>? Wide; public Func<int, int, string>? Glass;
    public bool Shutters, Flowerbox; public int SideCols, BackCols; public bool BlindBack, BlindLeft, BlindRight, NoVent, NoVentRight;
    public bool? Gutter; public bool NoLeftOverhang, NoRightOverhang; public double? GutterFrom; public Action<MassApi>? BackSlope; public bool NoGutterLeft;
    public string? Cornice; public string? ParapetMat; public string RoofMat = "";
}
#pragma warning restore CS0649

internal sealed class HipInfo { public double A0, A1, B0, B1, Ze, E; }

internal sealed class MassApi
{
    public double H, R, Tan, Hd, Yc, Xc, T, OV; public string WallMat = ""; public double DoorTop;
    public Func<double, double> FrontZ = null!, BackZ = null!, YOf = null!;
    public double RidgeTop, EaveZ, EaveTop; public HipInfo? Hip;
    /// <summary>Points on the mass for beacons: front gutter middle, front door.</summary>
    public double[]? GutterMark, DoorMark;
}

internal static partial class Builder
{
    /// <summary>One rectangular mass: plinth, walls, cladding, openings, roof (gable either way, hip or flat) and its gutters.</summary>
    internal static MassApi Mass(Scene sc, MassOpts o)
    {
        double H = o.H is double hh && hh != 0 ? hh : o.Floors * FH + 3, hdY = (o.Y1 - o.Y0) / 2, hdX = (o.X1 - o.X0) / 2, yc = (o.Y0 + o.Y1) / 2, xc = (o.X0 + o.X1) / 2;
        var ridgeY = o.Ridge == "y"; var hd = ridgeY ? hdX : hdY;
        double tan = Math.Tan((o.Pitch is double pp && pp != 0 ? pp : 36) * D2R), R = H + hd * tan, OV = o.Ov ?? 3.5, OX = o.Ox ?? 2.5, T = 2.2, TH = 1.4;
        bool thumb = o.Lod == "thumb"; var wm = WallMatOf(o.Tex, o.Color); bool sL = o.ShareLeft, sR = o.ShareRight;
        bool hip = o.Roof == "hip", flat = o.Roof == "flat"; var Hw = hip ? H - TH : H; // walls stop under the hip slabs
        var api = new MassApi { H = H, R = R, Tan = tan, Hd = hd, Yc = yc, Xc = xc, T = T, OV = OV, WallMat = wm };
        var show = o.Faces ?? new FaceSet();
        // plinth, notched where a chimney stands on its own footing
        double pl0 = o.X0 - (sL ? 0 : 0.5), pl1 = o.X1 + (sR ? 0 : 0.5);
        var plinth = o.Plinth ?? "stone";
        if (o.NotchRight != null)
        {
            sc.Solid(Box(pl0, o.Y0 - 0.5, 0, o.X1, o.Y1 + 0.5, Z0), plinth);
            sc.Solid(Box(o.X1, o.Y0 - 0.5, 0, pl1, o.NotchRight[0], Z0), plinth);
            sc.Solid(Box(o.X1, o.NotchRight[1], 0, pl1, o.Y1 + 0.5, Z0), plinth);
        }
        else sc.Solid(Box(pl0, o.Y0 - 0.5, 0, pl1, o.Y1 + 0.5, Z0), plinth);
        if (o.Roof == "gable" && !ridgeY) sc.Solid(Prism('x', new[] { P2(o.Y0, Z0), P2(o.Y1, Z0), P2(o.Y1, H), P2(yc, R), P2(o.Y0, H) }, o.X0, o.X1), wm);
        else if (o.Roof == "gable" && ridgeY) sc.Solid(Prism('y', new[] { P2(o.X0, Z0), P2(o.X1, Z0), P2(o.X1, H), P2(xc, R), P2(o.X0, H) }, o.Y0, o.Y1), wm);
        else sc.Solid(Box(o.X0, o.Y0, Z0, o.X1, o.Y1, Hw), wm);
        WallFace FF = new('y', o.Y1, 1), FB = new('y', o.Y0, -1), FR = new('x', o.X1, 1), FL = new('x', o.X0, -1);
        var belts = new List<double>(); for (int f = 1; f < o.Floors; f++) belts.Add(Z0 + f * FH);
        if (o.Belt == false) belts = new List<double>();
        TopG? gY = o.Roof == "gable" && ridgeY ? new TopG { Uc = xc, Half = hdX, Tan = tan } : null, gX = o.Roof == "gable" && !ridgeY ? new TopG { Uc = yc, Half = hdY, Tan = tan } : null;
        var leftZ0 = o.LeftFrom != 0 ? o.LeftFrom : Z0; // a garage covers the lower left wall
        var spc = SPEC[o.Tex]; var headExt = spc.Head == "cap" ? spc.Frame + 0.55 : spc.Head == "drip" ? spc.Frame + 0.8 : spc.Head == "lintel" ? 1.5 : 0;
        var topCeil = flat ? (o.Cornice != null ? H - 1.7 : H - 0.1) : Hw - (o.Roof == "gable" || hip ? tan : 0) - 0.1;
        double ceilOf(int fl) => fl < o.Floors - 1 ? Z0 + (fl + 1) * FH - (o.SlabUnder ?? (belts.Count > 0 ? 0.6 : 0)) - 0.1 : topCeil;
        var doorTop = Math.Min(15.6, ceilOf(0) - (o.DoorNoHead ? 0 : headExt));
        api.DoorTop = doorTop;
        // the base trim stops at doors
        var dhw = (o.DoorHalf != 0 ? o.DoorHalf : 4) + (o.DoorNoHead ? 0 : spc.Frame) + 0.1; var frontSkirt = (o.FrontSkirtGaps ?? new List<double[]>()).ToList();
        if (o.DoorCol >= 0)
        {
            var dU = o.DoorU ?? (o.ColsAt != null ? o.X0 + (o.X1 - o.X0) * o.ColsAt[o.DoorCol] : o.X0 + (o.X1 - o.X0) * (o.DoorCol + 0.5) / (o.Cols != 0 ? o.Cols : Math.Max(2, (int)JsRound((o.X1 - o.X0) / 15))));
            frontSkirt.Add(new[] { dU - dhw, dU + dhw });
            api.DoorMark = P3(dU, o.Y1 + 0.4, doorTop * 0.62);
        }
        CladOpts nos() => o.Skirt == false ? new CladOpts { Skirt = false } : new CladOpts();
        var faceList = new (WallFace F, double U0, double U1, TopG? G, bool Show, double Z, CladOpts Extra)[]
        {
            (FB, o.X0, o.X1, gY, show.Back, Z0, nos()),
            (FL, o.Y0, o.Y1, gX, show.Left, leftZ0, o.LeftFrom != 0 ? new CladOpts { Skirt = false } : nos()),
            (FF, o.X0, o.X1, gY, show.Front, Z0, nos().With(c => { c.Gaps = o.FrontGaps; c.SkirtGaps = frontSkirt; })),
            (FR, o.Y0, o.Y1, gX, show.Right, Z0, nos().With(c => { c.SkirtGaps = o.RightSkirtGaps; })),
        };
        if (!thumb) foreach (var fl in faceList)
            if (fl.Show) Clad(sc, fl.F, fl.U0, fl.U1, fl.Z, Hw, fl.G, o.Tex, o.Color, fl.Extra.With(c => { c.Belts = belts; c.Corners = o.Corners; c.CornerA = !(fl.F.Fk == 'y' && sL); c.CornerB = !(fl.F.Fk == 'y' && sR); }));
        o.Overlay?.Invoke(new Faces4 { Front = FF, Back = FB, Left = FL, Right = FR }, H);
        // openings on every side that shows
        if (!thumb)
        {
            double W = o.X1 - o.X0; int n = o.Cols != 0 ? o.Cols : Math.Max(2, (int)JsRound(W / 15)); double ww = o.WinW != 0 ? o.WinW : 7.5, wh = o.WinH != 0 ? o.WinH : 8.5, dh = o.DoorHalf != 0 ? o.DoorHalf : 4;
            var common = new OpeningOpts { Tex = o.Tex, WallMat = wm, DoorMat = o.DoorMat, Style = o.Style };
            void Row(WallFace F, double u0, double u1, int cols, int fl, bool front)
            {
                double zb = Z0 + fl * FH + 4.3, span = u1 - u0, zt = Math.Min(zb + wh, ceilOf(fl) - headExt);
                if (F == FL && zb - 2.5 < leftZ0) return;
                var at = F == FR && o.RightAt != null ? o.RightAt : null; var n2 = at != null ? at.Length : cols;
                for (int i = 0; i < n2; i++)
                {
                    var cx = at != null ? at[i] : o.ColsAt != null ? u0 + span * o.ColsAt[i] : u0 + span * (i + 0.5) / cols;
                    if (front && fl == 0 && o.DoorCol == i) { var dx = o.DoorU ?? cx; Opening(sc, F, dx - dh, dx + dh, Z0, doorTop, common.With(c => { c.Kind = "door"; c.NoHead = o.DoorNoHead; })); continue; }
                    if (front && o.SkipWin != null && o.SkipWin(fl, i)) continue;
                    if (!front && o.SkipBack != null && o.SkipBack(fl, i)) continue;
                    var wide = front && o.Wide != null ? o.Wide(fl, i) : 0; var w2 = wide != 0 ? wide / 2 : ww / 2;
                    Opening(sc, F, cx - w2, cx + w2, zb, zt, common.With(c => { c.Glass = front && o.Glass != null ? o.Glass(fl, i) : "glass"; c.Style = wide != 0 ? "picture" : o.Style; c.Shutters = front && o.Shutters; c.Flowerbox = front && o.Flowerbox; }));
                }
            }
            int sideCols = o.SideCols != 0 ? o.SideCols : Math.Max(1, (int)JsRound((o.Y1 - o.Y0) / 18)), backCols = o.BackCols != 0 ? o.BackCols : Math.Max(2, n - 1);
            for (int fl = 0; fl < o.Floors; fl++)
            {
                if (show.Back && !o.BlindBack) Row(FB, o.X0, o.X1, backCols, fl, false);
                if (show.Left && !o.BlindLeft) Row(FL, o.Y0, o.Y1, sideCols, fl, false);
                if (show.Front) Row(FF, o.X0, o.X1, n, fl, true);
                if (show.Right && !o.BlindRight) Row(FR, o.Y0, o.Y1, sideCols, fl, false);
            }
            if (o.Roof == "gable" && !o.NoVent)
            {
                if (ridgeY && R - H > 10)
                {
                    if (show.Front) Opening(sc, FF, xc - 2.6, xc + 2.6, H + 1.6, H + 7.4, common.With(c => { c.Style = "casement"; c.NoHead = true; }));
                    if (show.Back) Opening(sc, FB, xc - 2.6, xc + 2.6, H + 1.6, H + 7.4, common.With(c => { c.Style = "casement"; c.NoHead = true; }));
                }
                else if (!ridgeY && R - H > 6)
                {
                    double vr = Math.Min(3.2, (R - H) * 0.26), vz = H + (R - H) * 0.38;
                    if (show.Right && !o.NoVentRight) Vent(sc, FR, yc, vz, vr);
                    if (show.Left) Vent(sc, FL, yc, vz, vr);
                }
            }
        }
        // roof
        api.FrontZ = y => R + T - Math.Abs(y - yc) * tan;
        api.BackZ = api.FrontZ;
        api.YOf = z => yc + (R + T - z) / tan;
        api.RidgeTop = R + T;
        api.EaveZ = flat ? H : H - OV * tan;
        api.EaveTop = api.EaveZ + T;
        double[] slopeN(int sy) { var a = Math.Atan(tan); return new[] { 0, sy * Math.Sin(a), Math.Cos(a) }; }
        double[] slopeNx(int sx) { var a = Math.Atan(tan); return new[] { sx * Math.Sin(a), 0, Math.Cos(a) }; }
        var gutters = !thumb && o.Gutter != false;
        if (o.Roof == "gable" && !ridgeY)
        {
            double ox0 = o.X0 - (o.NoLeftOverhang ? 0 : OX), ox1 = o.X1 + (o.NoRightOverhang ? 0 : OX), gx0 = o.GutterFrom ?? ox0;
            double ye1 = o.Y1 + OV, ye0 = o.Y0 - OV, ze = H - OV * tan;
            if (gutters && show.Back) { sc.Solid(Box(gx0, ye0 - 0.4, ze - 2, ox1, ye0 + 1.6, ze), "metal"); Downspout(sc, FB, o.X0 + 0.9, ze - 2, OV - 0.6); }
            sc.Solid(Prism('x', new[] { P2(yc, R), P2(ye0, ze), P2(ye0, ze + T), P2(yc, R + T) }, ox0, ox1), o.RoofMat);
            o.BackSlope?.Invoke(api);
            if (gutters) { sc.Solid(Box(gx0, ye1 - 1.6, ze - 2, ox1, ye1 + 0.4, ze), "metal"); Downspout(sc, FF, o.X1 - 0.9, ze - 2, OV - 0.6); }
            api.GutterMark = P3((gx0 + ox1) / 2, ye1 - 0.6, ze);
            sc.Solid(Prism('x', new[] { P2(yc, R), P2(ye1, ze), P2(ye1, ze + T), P2(yc, R + T) }, ox0, ox1), o.RoofMat);
            if (!thumb)
            {
                foreach (var sy in new[] { 1, -1 })
                {
                    var sh = new List<double[][]>();
                    for (int c = 1; c <= 4; c++) { var y = yc + sy * (OV + hdY) * c / 5; sh.Add(new[] { P3(ox0, y, api.FrontZ(y) + TEX), P3(ox1, y, api.FrontZ(y) + TEX) }); }
                    sc.Segs(sh, "faint", slopeN(sy));
                }
            }
            // ridge cap: a board lying on each slope, meeting at the ridge
            double rt = R + T, cw = 1.2, cx0 = ox0 - (o.NoLeftOverhang ? 0 : 0.3), cx1 = ox1 + (o.NoRightOverhang ? 0 : 0.3);
            foreach (var sy in new[] { -1, 1 }) sc.Solid(Prism('x', new[] { P2(yc, rt), P2(yc + sy * cw, rt - cw * tan), P2(yc + sy * cw, rt - cw * tan + 0.8), P2(yc, rt + 0.8) }, cx0, cx1), o.RoofMat);
        }
        else if (o.Roof == "gable" && ridgeY)
        {
            double oxL = o.NoLeftOverhang ? 0 : OV, oxR = o.NoRightOverhang ? 0 : OV, zeL = H - oxL * tan, zeR = H - oxR * tan, yb0 = o.Y0 - 1.5, yb1 = o.Y1 + 2;
            if (gutters && oxL > 0) { sc.Solid(Box(o.X0 - oxL - 0.4, yb0, zeL - 2, o.X0 - oxL + 1.6, yb1, zeL), "metal"); Downspout(sc, FL, o.Y0 + 3, zeL - 2, oxL - 0.6); }
            sc.Solid(Prism('y', new[] { P2(xc, R), P2(o.X0 - oxL, zeL), P2(o.X0 - oxL, zeL + T), P2(xc, R + T) }, yb0, yb1), o.RoofMat);
            if (gutters && oxR > 0) { Downspout(sc, FR, o.Y1 - 3, zeR - 2, oxR - 0.6); sc.Solid(Box(o.X1 + oxR - 1.6, yb0, zeR - 2, o.X1 + oxR + 0.4, yb1, zeR), "metal"); }
            sc.Solid(Prism('y', new[] { P2(xc, R), P2(o.X1 + oxR, zeR), P2(o.X1 + oxR, zeR + T), P2(xc, R + T) }, yb0, yb1), o.RoofMat);
            api.GutterMark = P3(o.X1 + oxR - 0.6, (yb0 + yb1) / 2, zeR);
            if (!thumb)
            {
                foreach (var sx in new[] { 1, -1 })
                {
                    var sh = new List<double[][]>(); var edge = sx > 0 ? o.X1 + oxR : o.X0 - oxL;
                    for (int c = 1; c <= 4; c++) { double xx = xc + (edge - xc) * c / 5, zz = R + T - Math.Abs(xx - xc) * tan + TEX; sh.Add(new[] { P3(xx, yb0, zz), P3(xx, yb1, zz) }); }
                    sc.Segs(sh, "faint", slopeNx(sx));
                }
            }
            double rt2 = R + T, cw2 = 1.1;
            foreach (var sx in new[] { -1, 1 }) sc.Solid(Prism('y', new[] { P2(xc, rt2), P2(xc + sx * cw2, rt2 - cw2 * tan), P2(xc + sx * cw2, rt2 - cw2 * tan + 0.8), P2(xc, rt2 + 0.8) }, yb0 - 0.3, yb1 + 0.3), o.RoofMat);
        }
        else if (hip)
        {
            // four slabs that meet on vertical planes over the hip lines; the walls stop under them
            double a0 = o.X0 - OV, A1 = o.X1 + OV, b0 = o.Y0 - OV, b1 = o.Y1 + OV, ze2 = H - OV * tan, e = hd + OV; bool clipped = o.NoRightOverhang; double xmax = clipped ? o.X1 : A1;
            double r0 = Math.Min(a0 + e, (a0 + A1) / 2), rr1 = Math.Max(A1 - e, (a0 + A1) / 2), zt2 = ze2 + e * tan;
            var zf = new Dictionary<string, Func<double, double, double>>
            {
                ["front"] = (x, y) => ze2 + (b1 - y) * tan, ["back"] = (x, y) => ze2 + (y - b0) * tan,
                ["left"] = (x, y) => ze2 + (x - a0) * tan, ["right"] = (x, y) => ze2 + (A1 - x) * tan,
            };
            var plan = new Dictionary<string, List<double[]>>
            {
                ["front"] = r0 < rr1 ? new() { P2(a0, b1), P2(A1, b1), P2(rr1, yc), P2(r0, yc) } : new() { P2(a0, b1), P2(A1, b1), P2(r0, yc) },
                ["back"] = r0 < rr1 ? new() { P2(A1, b0), P2(a0, b0), P2(r0, yc), P2(rr1, yc) } : new() { P2(A1, b0), P2(a0, b0), P2(r0, yc) },
                ["left"] = new() { P2(a0, b0), P2(a0, b1), P2(r0, yc) },
                ["right"] = new() { P2(A1, b1), P2(A1, b0), P2(rr1, yc) },
            };
            void Slab(string k) { var pl = clipped ? ClipX(plan[k], xmax) : plan[k]; if (pl.Count >= 3) sc.Solid(SlabOver(pl, zf[k], TH), o.RoofMat); }
            api.Hip = new HipInfo { A0 = a0, A1 = xmax, B0 = b0, B1 = b1, Ze = ze2, E = e };
            api.FrontZ = y => ze2 + (b1 - y) * tan;
            api.BackZ = y => ze2 + (y - b0) * tan;
            api.YOf = z => b1 - (z - ze2) / tan;
            api.RidgeTop = zt2;
            double gz1 = ze2 - TH, gz0 = gz1 - 1.8, gEnd = clipped ? xmax : A1 + 1.6;
            if (gutters)
            {
                sc.Solid(Box(a0 - 1.6, b0 - 1.6, gz0, gEnd, b0 + 0.2, gz1), "metal");
                Downspout(sc, FB, o.X0 + 0.9, gz0, OV);
                if (!o.NoGutterLeft) sc.Solid(Box(a0 - 1.6, b0 + 0.2, gz0, a0 + 0.2, b1 - 0.2, gz1), "metal");
            }
            Slab("back"); Slab("left");
            o.BackSlope?.Invoke(api);
            if (gutters && !clipped) sc.Solid(Box(A1 - 0.2, b0 + 0.2, gz0, A1 + 1.6, b1 - 0.2, gz1), "metal");
            Slab("right");
            if (gutters) { sc.Solid(Box(a0 - 1.6, b1 - 0.2, gz0, gEnd, b1 + 1.6, gz1), "metal"); Downspout(sc, FF, o.X1 - 0.9, gz0, OV); }
            api.GutterMark = P3((a0 + gEnd) / 2, b1 + 0.7, gz1);
            Slab("front");
            if (!thumb)
            {
                foreach (var sy in new[] { 1, -1 })
                {
                    var sh3 = new List<double[][]>();
                    for (int c3 = 1; c3 <= 4; c3++) { double ee = e * c3 / 5, yy = sy > 0 ? b1 - ee : b0 + ee; sh3.Add(new[] { P3(a0 + ee, yy, ze2 + ee * tan + TEX), P3(Math.Min(xmax, A1 - ee), yy, ze2 + ee * tan + TEX) }); }
                    sc.Segs(sh3, "faint", slopeN(sy));
                }
                if (r0 < rr1) foreach (var sy in new[] { -1, 1 }) sc.Solid(Prism('x', new[] { P2(yc, zt2), P2(yc + sy, zt2 - tan), P2(yc + sy, zt2 - tan + 0.7), P2(yc, zt2 + 0.7) }, r0, Math.Min(rr1, xmax)), o.RoofMat);
            }
            api.EaveTop = ze2;
        }
        else if (flat)
        {
            // parapet on the walls, a coping on the parapet; a cornice and brackets on a street face
            double pa = o.X0 + (sL ? 0.6 : -0.7), pb = o.X1 + (sR ? -0.6 : 0.7);
            sc.Solid(Box(pa, o.Y0 - 0.7, H, pb, o.Y1 + 0.7, H + 2.6), o.ParapetMat ?? wm);
            if (o.Cornice != null)
            {
                sc.Solid(Box(o.X0 + (sL ? 0.6 : -2.5), o.Y1 + 0.7, H, o.X1 + (sR ? -0.6 : 2.5), o.Y1 + 2.5, H + 2.6), o.Cornice);
                if (!sR) sc.Solid(Box(o.X1 + 0.7, o.Y0 - 0.7, H, o.X1 + 2.5, o.Y1 + 0.7, H + 2.6), o.Cornice);
                if (!sL) sc.Solid(Box(o.X0 - 2.5, o.Y0 - 0.7, H, o.X0 - 0.7, o.Y1 + 0.7, H + 2.6), o.Cornice);
                if (!thumb) for (var bx = o.X0 + 2.4; bx < o.X1 - 1; bx += 4.4) sc.Solid(Box(bx - 0.45, o.Y1, H - 1.6, bx + 0.45, o.Y1 + 2.4, H), o.Cornice);
            }
            sc.Solid(Box(o.X0 + (sL ? 0.6 : -1.0), o.Y0 - 1.0, H + 2.6, o.X1 + (sR ? -0.6 : 1.0), o.Y1 + 1.0, H + 3.2), "metal");
            sc.Decal(new List<double[]> { P3(o.X0 + 1.4, o.Y0 + 1.4, H + 3.22), P3(o.X1 - 1.4, o.Y0 + 1.4, H + 3.22), P3(o.X1 - 1.4, o.Y1 - 1.4, H + 3.22), P3(o.X0 + 1.4, o.Y1 - 1.4, H + 3.22) }, o.RoofMat, 2, true, "", new double[] { 0, 0, 1 });
            o.BackSlope?.Invoke(api);
            // scuppers through the back parapet, downspouts down the back corners
            if (gutters && show.Back)
                foreach (var s in new[] { (o.X0 + 0.7, !sL), (o.X1 - 0.7, !sR) })
                {
                    if (!s.Item2) continue;
                    sc.Solid(FB.Box(s.Item1 - 0.7, s.Item1 + 0.7, H + 0.2, H + 1.2, 0.7, 2.0), "metal");
                    Downspout(sc, FB, s.Item1, H + 0.2, 2.0, 0.75);
                }
            api.GutterMark = P3(xc, (o.Y0 + o.Y1) / 2, H + 3.2);
            api.EaveTop = H + 3.2;
        }
        return api;
    }
}
