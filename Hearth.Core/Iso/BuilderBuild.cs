using static Hearth.Core.Iso.IsoMath;

namespace Hearth.Core.Iso;

public static class HomeBuilder
{
    /// <summary>Build the scene for a set of choices. lod "thumb" drops detail for tiles. extras adds the parts Hearth's beacons sit on (meter, survey stake, ladder).</summary>
    public static Scene Build(HomeParams p0, string? lod = null, Extras extras = Extras.None) => Builder.Build(p0, lod, extras);
    public static RenderResult Render(Scene scene, double[] frame, RenderOptions? opt = null) => IsoRender.Render(scene, frame, opt);
}

internal static partial class Builder
{
    internal static Scene Build(HomeParams p0, string? lod, Extras extras)
    {
        var p = HomeOptions.Normalize(p0); var t = HomeOptions.TypeOf(p.Type); var sc = new Scene(); var thumb = lod == "thumb";
        string roof = "r-" + p.RoofColor, door = "d-" + p.Door;
        double fpx0 = 0, fpx1 = 0, fpy0 = 0, fpy1 = 0; var deferred = new List<Action>(); double[] anchorHome = P3(0, 0, 0); double[]? anchorUnit = null;
        double doorX = 0, frontY = 0, frontW = 10, eave = 3; string fenceMat = "trim"; double[]? garageBox = null; Rect2? ladderRect = null;
        var look = new Look { Tex = p.Wall, Color = p.WallColor };

        if (t.House)
        {
            // proportions carry each type; hip roofs sit lower and shorter so the walls still read
            var hip = p.Roof == "hip";
            double W, D, specH, pitch, ov, winW = 0, winH = 0; int cols, doorCol = 1, floors = 1; string style; bool belt = false, shutters = false, flowerbox = false; Func<int, int, double>? wide = null;
            switch (p.Type)
            {
                case "bungalow": W = 64; D = 34; specH = 19; pitch = hip ? 20 : 24; ov = hip ? 3.2 : 4.2; cols = 4; style = "hung"; winH = 8; wide = (f, i) => f == 0 && i == 2 ? 15 : 0; break;
                case "cottage": W = 50; D = 34; specH = 19; pitch = hip ? 36 : 50; ov = hip ? 2.4 : 2.6; cols = 3; style = "grid"; winW = 6.6; winH = 7.6; shutters = true; flowerbox = true; break;
                default: W = 44; D = 36; specH = 2 * FH + 3; floors = 2; pitch = hip ? 30 : 38; ov = 3.2; cols = 3; style = "hung"; belt = true; break;
            }
            double x0 = -W / 2, x1 = W / 2, y0 = -D / 2, y1 = D / 2, tanM = Math.Tan(pitch * D2R);
            bool portico = p.Type == "storey2" && p.Porch == "stoop", gableChim = p.Type == "cottage" && p.Chimney;
            doorX = x0 + W * (doorCol + 0.5) / cols;
            frontY = p.Porch == "porch" ? y1 + 13.8 : portico ? y1 + 10.8 : StepsEnd(y1, p.Porch == "stoop" ? 2 : 1);
            frontW = p.Porch == "porch" || portico ? 13 : 7;
            eave = Math.Max(ov, 2.5) + 2.2;
            fpx0 = x0; fpx1 = x1; fpy0 = y0; fpy1 = y1;
            if (extras.HasFlag(Extras.Ladder) && !thumb) ladderRect = new Rect2(x1, y0, x1 + 6.5, y0 + 3.6);
            double gw = p.Garage == "double" ? 34 : p.Garage == "single" ? 21 : 0;
            if (gw != 0) fpx0 = x0 - gw - 2.4;
            if (gableChim) fpx1 = x1 + 5;
            // the garage's shed roof stays under the main eave or rake, and under the first belt course
            double gh = 14, gTop = 0, gm = 0;
            if (gw != 0)
            {
                var cap = hip ? specH - ov * tanM - 1.4 - 0.2 : p.Roof == "flat" ? specH - 0.4 : specH + D / 2 * tanM - Math.Max(D / 2 + 2, D / 2 + 1.2) * tanM - 0.3;
                if (belt) cap = Math.Min(cap, Z0 + FH - 0.7);
                gTop = Math.Max(gh + 1.9, Math.Min(gh + 4.9, cap)); gm = (gTop - 1.7 - gh) / gw;
            }
            deferred.Add(() =>
            {
                if (gw != 0)
                {
                    double gx0 = x0 - gw, gy0 = y0, gy1 = y1 - 1; var wmG = WallMatOf(p.Wall, p.WallColor); var slope = new TopG { M = gm, Ua = gx0 };
                    sc.Solid(Box(gx0 - 0.4, gy0 - 0.4, 0, x0 - 0.5, gy1 + 0.4, Z0), "stone");
                    sc.Solid(Prism('y', new[] { P2(gx0, Z0), P2(x0, Z0), P2(x0, gTop - 1.7), P2(gx0, gh) }, gy0, gy1), wmG);
                    WallFace GF = new('y', gy1, 1), GB = new('y', gy0, -1), GL = new('x', gx0, -1);
                    var dd = new[] { gx0 + 3, x0 - 3 };
                    if (!thumb)
                    {
                        Clad(sc, GB, gx0, x0, Z0, gh, slope, p.Wall, p.WallColor, new CladOpts { CornerB = false });
                        Clad(sc, GL, gy0, gy1, Z0, gh, null, p.Wall, p.WallColor, new CladOpts());
                        Opening(sc, GL, (gy0 + gy1) / 2 - 3, (gy0 + gy1) / 2 + 3, 6, 11, new OpeningOpts { Tex = p.Wall, WallMat = wmG, DoorMat = door, Style = p.Wall == "smooth" ? "pane" : "casement" });
                        Clad(sc, GF, gx0, x0, Z0, gh, slope, p.Wall, p.WallColor, new CladOpts { CornerB = false, SkirtGaps = new() { new[] { dd[0] - 1.1, dd[1] + 1.1 } } });
                        sc.Decal(GF.Quad(dd[0] - 1, dd[1] + 1, Z0, 12.4, 0.1), "trim", GF.Shade(-1));
                        sc.Decal(GF.Quad(dd[0], dd[1], Z0, 11.6, 0.14), "metal", GF.Shade(-1));
                        var segs = new List<double[][]>(); for (var z = 4.5; z < 11.4; z += 2.3) segs.Add(new[] { GF.P(dd[0], z, 0.18), GF.P(dd[1], z, 0.18) });
                        if (p.Garage == "double") segs.Add(new[] { GF.P((dd[0] + dd[1]) / 2, Z0, 0.18), GF.P((dd[0] + dd[1]) / 2, 11.6, 0.18) });
                        sc.Segs(segs, "mull", GF.N);
                        sc.Solid(GF.Box(dd[0] - 1.4, dd[1] + 1.4, 12.4, 13.1, 0, 0.8), "trim");
                    }
                    sc.Solid(Prism('y', new[] { P2(gx0 - 2.4, gh - 2.4 * gm), P2(x0, gTop - 1.7), P2(x0, gTop), P2(gx0 - 2.4, gh - 2.4 * gm + 1.7) }, gy0 - 2, gy1 + 2.2), roof);
                    garageBox = new[] { gx0 + 3, x0 - 3, gy1 };
                    sc.Marks["garage"] = P3((dd[0] + dd[1]) / 2, gy1 + 0.4, 7);
                }
                var dorm = p.Type == "cottage" && !(hip && p.Porch == "porch");
                var mo = new MassOpts
                {
                    X0 = x0, X1 = x1, Y0 = y0, Y1 = y1, Floors = floors, H = specH, Pitch = pitch, Ov = ov, Roof = p.Roof, Color = p.WallColor, RoofMat = roof, Tex = p.Wall,
                    DoorCol = doorCol, DoorMat = door, Cols = cols, Lod = lod, Style = p.Wall == "smooth" ? "pane" : style, Wide = wide, WinW = winW, WinH = winH,
                    Shutters = shutters, Flowerbox = flowerbox, Belt = belt ? null : false, NoVentRight = gableChim,
                    NoRightOverhang = gableChim, NotchRight = gableChim ? new[] { -4.8, 4.8 } : null, RightAt = gableChim ? new[] { -10.1, 10.1 } : null, RightSkirtGaps = gableChim ? new() { new[] { -4.8, 4.8 } } : null,
                    LeftFrom = gw != 0 ? gTop : 0, GutterFrom = gw != 0 ? x0 : null, NoGutterLeft = gw > 0,
                    DoorNoHead = portico, FrontGaps = portico ? new() { new[] { doorX - 8.2, doorX + 8.2 } } : null,
                    BackSlope = p.Chimney && p.Roof != "flat" && !gableChim ? a => { sc.Marks["chimney"] = ChimneyBack(sc, a, x0 + W * 0.2, p.Type == "bungalow" ? 9 : 6, lod, look); } : null,
                };
                var api = Mass(sc, mo);
                if (api.GutterMark != null) sc.Marks["gutter"] = api.GutterMark;
                if (api.DoorMark != null) sc.Marks["door"] = api.DoorMark;
                if (p.Chimney && p.Roof == "flat") sc.Marks["chimney"] = ChimneyFlat(sc, x0 + 6, y0 + 6, api.H + 3.2, lod, look);
                if (gableChim) sc.Marks["chimney"] = ChimneyGableEnd(sc, x1, api.H, api.RidgeTop - (hip ? 0 : api.T), lod, look);
                if (dorm) foreach (var x in p.Solar ? new[] { x0 + W * 0.27 } : new[] { x0 + W * 0.3, x0 + W * 0.66 }) Dormer(sc, api, x, y1 - 4, api.WallMat, roof, door, p.Wall, lod);
                if (p.Solar && !thumb)
                {
                    var porchEnd = p.Porch == "porch" && floors == 1 ? Math.Min(x1 - 1, doorX + 12) + 2 : -1e9;
                    if (p.Roof == "flat") sc.Marks["solar"] = SolarFlat(sc, Math.Max(x0 + W * 0.42, porchEnd), x1 - 5, y0 + 6, y1 - 6, api.H + 3.2);
                    else if (p.Roof == "hip")
                    {
                        double hb1 = api.Hip!.B1, yb = hb1 - 3.4, ya = yb - (api.Hd + api.OV) * (dorm ? 0.5 : 0.62), ey = hb1 - ya;
                        double xa = Math.Max(Math.Max(api.Hip.A0 + ey + 0.6, x0 + W * (dorm ? 0.46 : 0.4)), porchEnd), xb = api.Hip.A1 - ey - 0.6;
                        if (xb - xa > 6) sc.Marks["solar"] = SolarSlope(sc, api, xa, xb, ya, yb);
                    }
                    else
                    {
                        var xs0 = Math.Max(dorm ? x0 + W * 0.46 : x0 + W * 0.48, porchEnd);
                        if (x1 - 3 - xs0 > 6) sc.Marks["solar"] = SolarSlope(sc, api, xs0, x1 - 3, y1 + api.OV - (api.Hd + api.OV) * (dorm ? 0.62 : 0.78), y1 + api.OV - 3);
                    }
                }
                if (p.Porch == "none") Steps(sc, doorX, y1, 10, 1);
                else if (p.Porch == "stoop" && !portico) Steps(sc, doorX, y1, 12, 2);
                else if (portico)
                {
                    // a landing at sill height, a step down, two columns carrying an entablature and a pediment
                    sc.Solid(Box(doorX - 7.4, y1 + 0.5, 0, doorX + 7.4, y1 + 8.2, Z0), "stone");
                    sc.Solid(Box(doorX - 6.3, y1 + 8.2, 0, doorX + 6.3, y1 + 10.8, Z0 / 2), "stone");
                    if (!thumb)
                    {
                        foreach (var x in new[] { doorX - 5.6, doorX + 5.6 }) { sc.Solid(Box(x - 0.9, y1 + 5.6, Z0, x + 0.9, y1 + 7.4, Z0 + 0.6), "stone"); sc.Solid(Prism('z', Ngon(x, y1 + 6.5, 0.75, 12), Z0 + 0.6, 15.8), "trim", true); }
                        sc.Solid(Box(doorX - 7, y1, 15.8, doorX + 7, y1 + 7.8, 17.4), "trim");
                        var s = 3.6 / 7.4;
                        sc.Solid(Prism('y', new[] { P2(doorX - 7.4, 17.4), P2(doorX + 7.4, 17.4), P2(doorX, 21) }, y1, y1 + 8.2), "trim");
                        foreach (var sx in new[] { -1, 1 }) sc.Solid(Prism('y', new[] { P2(doorX, 21), P2(doorX + sx * 7.9, 21 - 7.9 * s), P2(doorX + sx * 7.9, 21 - 7.9 * s + 0.9), P2(doorX, 21.9) }, y1, y1 + 8.6), roof);
                    }
                }
                else if (p.Porch == "porch")
                {
                    double px0 = Math.Max(x0 + 1, doorX - 12), px1 = Math.Min(x1 - 1, doorX + 12), py = y1 + 11, deck = 2.4, yd0 = y1 + 0.5;
                    var postX = new[] { px0 + 0.8, px1 - 0.8 };
                    sc.Solid(Box(px0, yd0, 0, px1, py, deck), "deck");
                    if (!thumb) sc.Segs(new[] { px0 + 4, px0 + 8, px1 - 8, px1 - 4 }.Select(x => new[] { P3(x, py + 0.02, 0), P3(x, py + 0.02, deck) }).ToList(), "faint", new double[] { 0, 1, 0 });
                    sc.Solid(Box(doorX - 4.2, py, 0, doorX + 4.2, py + 2.8, 1.2), "deck");
                    sc.Marks["porch"] = P3((px0 + px1) / 2, py - 1, deck + 0.2);
                    if (floors > 1)
                    {
                        // a shed roof hung from the wall above the belt course, carried at the front by a beam on posts
                        double zr0 = Z0 + FH + 0.8, run = py + 1.2 - y1, zbt = zr0 - 3.6 * (py - 0.2 - y1) / run;
                        foreach (var x in postX) sc.Solid(Box(x - 0.7, py - 1.6, deck, x + 0.7, py - 0.2, zbt - 1.4), "trim");
                        sc.Solid(Box(px0, py - 1.6, zbt - 1.4, px1, py - 0.2, zbt), "trim");
                        sc.Solid(Prism('x', new[] { P2(y1, zr0), P2(py + 1.2, zr0 - 3.6), P2(py + 1.2, zr0 - 2.3), P2(y1, zr0 + 1.3) }, px0 - 1, px1 + 1), roof);
                    }
                    else
                    {
                        // cross-gable porch: its eaves meet the main slope above the main eave
                        double zp2 = Math.Max(api.EaveTop + 0.6, deck + 13), hw = (px1 - px0) / 2, pc = (px0 + px1) / 2;
                        double tanP = Math.Min(Math.Tan(36 * D2R), (api.RidgeTop - 2.5 - zp2) / (hw + 1)), zr2 = zp2 + (hw + 1) * tanP;
                        foreach (var x in postX) sc.Solid(Box(x - 0.7, py - 1.6, deck, x + 0.7, py - 0.2, zp2 - 1.4), "trim");
                        sc.Solid(Box(px0, py - 1.6, zp2 - 1.4, px1, py - 0.2, zp2), "trim");
                        if (!thumb)
                        {
                            // side beams reach back until they would meet the main roof
                            var ys = p.Roof == "flat" ? y1 + 1.2 : Math.Min(api.Hip != null ? api.Hip.B1 : y1 + api.OV, api.YOf(zp2 - 1.4)) + 0.05;
                            ys = Math.Min(ys, py - 2.5);
                            foreach (var x in postX) sc.Solid(Box(x - 0.45, ys, zp2 - 1.4, x + 0.45, py - 1.6, zp2), "trim");
                        }
                        if (p.Roof == "flat") sc.Solid(Box(px0 - 1, y1 + 1.2, zp2, px1 + 1, py + 1.2, zp2 + 1.6), roof);
                        else
                        {
                            WedgeRoof(sc, api, px0 - 1, px1 + 1, pc, py + 1.2, zp2, zr2, roof);
                            var PF = new WallFace('y', py + 1.2, 1);
                            sc.Decal(new List<double[]> { PF.P(px0 + 0.6, zp2 + 0.4, 0.02), PF.P(pc, zr2 - 1, 0.02), PF.P(px1 - 0.6, zp2 + 0.4, 0.02) }, "trim", PF.Shade(-1), true, "", PF.N);
                        }
                    }
                    if (!thumb)
                    {
                        Railing(sc, new[] { P2(postX[0] + 0.7, py - 0.9), P2(doorX - 4.4, py - 0.9) }, deck, 8.6, "trim", 1.6, postA: false);
                        Railing(sc, new[] { P2(doorX + 4.4, py - 0.9), P2(postX[1] - 0.7, py - 0.9) }, deck, 8.6, "trim", 1.6, postB: false);
                        Railing(sc, new[] { P2(postX[1], yd0 + 1.6), P2(postX[1], py - 1.6) }, deck, 8.6, "trim", 1.6, postB: false);
                        Railing(sc, new[] { P2(postX[0], yd0 + 1.6), P2(postX[0], py - 1.6) }, deck, 8.6, "trim", 1.6, postB: false);
                    }
                }
                if (extras != Extras.None && !thumb) HouseExtras(sc, x0, x1, y0, y1, gw, gableChim, api, extras);
            });
            anchorHome = P3(0, 0, specH + 24);
        }
        else if (p.Type == "townhouse")
        {
            double uw = 22, D2 = 40, xs = -uw * 3 / 2; int n2 = 3; var pitches = new double[] { 44, 47, 42 };
            fpx0 = xs; fpx1 = -xs; fpy0 = -D2 / 2; fpy1 = D2 / 2 + 4.4;
            frontY = StepsEnd(D2 / 2, 2); fenceMat = "metal"; eave = 3;
            doorX = xs + p.Unit * uw + uw * 0.3;
            deferred.Add(() =>
            {
                for (int u = 0; u < n2; u++)
                {
                    bool mine = u == p.Unit, gable = p.Roof == "gable"; double ux0 = xs + u * uw, hx = ux0 + uw * 0.3;
                    var api = Mass(sc, new MassOpts
                    {
                        X0 = ux0, X1 = ux0 + uw, Y0 = -D2 / 2, Y1 = D2 / 2, Floors = 2, Pitch = pitches[u], Roof = p.Roof, Ridge = "y", Ov = 2.6,
                        Color = mine ? p.WallColor : (u % 2 == 1 ? "nbr1" : "nbr0"), RoofMat = mine ? roof : "nbrroof", Tex = mine ? p.Wall : (u % 2 == 1 ? "brick" : "smooth"),
                        DoorCol = 0, DoorU = hx, DoorHalf = 3.0, DoorNoHead = true, Cols = 2, BackCols = 2, ColsAt = new[] { 0.3, 0.705 }, DoorMat = mine ? door : "nbrdoor", Lod = lod,
                        Faces = new FaceSet { Front = true, Back = true, Left = u == 0, Right = u == n2 - 1 }, ShareLeft = u > 0, ShareRight = u < n2 - 1,
                        NoLeftOverhang = u > 0, NoRightOverhang = u < n2 - 1, Style = mine && p.Wall == "smooth" ? "pane" : "tall", WinW = 5.0, WinH = 10,
                        Cornice = !gable ? "trim" : null,
                    });
                    var Y = D2 / 2;
                    if (!thumb)
                    {
                        Steps(sc, hx, Y, 9, 2);
                        foreach (var x in new[] { hx - 3.7, hx + 3.7 }) sc.Solid(Prism('x', new[] { P2(Y, 13.0), P2(Y, 16.0), P2(Y + 3.4, 16.0) }, x - 0.4, x + 0.4), "trim");
                        sc.Solid(Box(hx - 4.2, Y, 16.0, hx + 4.2, Y + 4.4, 17.2), mine ? roof : "nbrroof");
                        if (gable && u < n2 - 1) { PipeDown(sc, new WallFace('y', Y, 1), ux0 + uw, api.H); PipeDown(sc, new WallFace('y', -Y, -1), ux0 + uw, api.H); }
                    }
                    if (!gable && u < n2 - 1) sc.Solid(Box(ux0 + uw - 0.6, -D2 / 2 - 1.0, api.H, ux0 + uw + 0.6, D2 / 2 + 2.5, api.H + 5.2), mine || u + 1 == p.Unit ? "stone" : "w-nbr0");
                    if (mine)
                    {
                        if (p.Solar && !thumb)
                        {
                            if (!gable) sc.Marks["solar"] = SolarFlat(sc, ux0 + 4, ux0 + uw - 4, -D2 / 2 + 5, D2 / 2 - 6, api.H + 3.2);
                            else { var a = Math.Atan(api.Tan); var xcu = ux0 + uw / 2; var R = api.R; var T = api.T; var tn = api.Tan; sc.Marks["solar"] = SolarOn(sc, 'x', x => R + T - (x - xcu) * tn, -D2 / 2 + 4, D2 / 2 - 6, xcu + 2, ux0 + uw - 1.5, new[] { Math.Sin(a), 0, Math.Cos(a) }); }
                        }
                        anchorUnit = P3(ux0 + uw / 2, D2 / 2 + 1, api.H * 0.62);
                        sc.Marks["door"] = P3(hx, Y + 0.4, 9);
                        sc.Marks["gutter"] = P3(ux0 + uw / 2, 0, api.RidgeTop);
                        if (extras.HasFlag(Extras.Meter) && !thumb) FrontMeter(sc, new WallFace('y', Y, 1), ux0 + uw - 2.6, 5.2);
                    }
                }
            });
            anchorHome = P3(xs + (p.Unit + 0.5) * uw, 0, 2 * FH + 3 + 30);
        }
        else if (p.Type == "plex")
        {
            double W3 = 36, D3 = 44, x03 = -W3 / 2, x13 = W3 / 2, y03 = -D3 / 2, y13 = D3 / 2, Zb = Z0 + FH, run3 = 1.6; int nst = 10; double rise = Zb / nst;
            var yBot = y13 + 7 + nst * run3;
            fpx0 = x03 - 2.5; fpx1 = x13 + 2.5; fpy0 = y03; fpy1 = yBot;
            frontY = yBot + 1; doorX = x03 + 6; fenceMat = "metal"; eave = 2;
            deferred.Add(() =>
            {
                var api = Mass(sc, new MassOpts
                {
                    X0 = x03, X1 = x13, Y0 = y03, Y1 = y13, Floors = 3, Roof = "flat", Color = p.WallColor, RoofMat = roof, Tex = p.Wall,
                    Cornice = "trim", DoorCol = -1, Cols = 3, BackCols = 3, DoorMat = door, Lod = lod, Glass = (f, i) => f + 1 == p.Floor ? "mine" : "glass", Style = p.Wall == "smooth" ? "pane" : "tall", WinW = 6.4, WinH = 9.2,
                    SkipWin = (f, i) => i == 0 || (f == 0 && i == 1), SideCols = 1, Belt = false, BlindLeft = true, SlabUnder = 1.2, FrontSkirtGaps = new() { new[] { x03 + 1.2, x03 + 10.8 } },
                });
                if (p.Solar && !thumb) sc.Marks["solar"] = SolarFlat(sc, x03 + 6, x13 - 6, y03 + 6, y13 - 8, api.H + 3.2);
                sc.Marks["gutter"] = P3(0, 0, api.H + 3.2);
                var FY = new WallFace('y', y13, 1);
                for (int f = 1; f < 3; f++)
                {
                    var zb = Z0 + f * FH;
                    if (!thumb) Opening(sc, FY, x03 + 2, x03 + 10, zb, zb + 13.4, new OpeningOpts { Kind = "door", Tex = p.Wall, WallMat = api.WallMat, DoorMat = f + 1 == p.Floor ? door : "nbrdoor" });
                    sc.Solid(Box(x03 + 0.6, y13, zb - 1.2, x13 - 0.6, y13 + 7, zb), "metal");
                    if (!thumb) Railing(sc, new[] { P2(x03 + 1.6, y13 + 6.65), P2(f == 1 ? x13 - 11.2 : x13 - 1.6, y13 + 6.65) }, zb, zb + 6.4, "metal", 1.4, postA: false, postB: f == 1);
                }
                // columns carry the balconies, one length per storey
                if (!thumb) foreach (var x in new[] { x03 + 1.1, x13 - 1.1 })
                    foreach (var zz in new[] { new[] { 0, Zb - 1.2 }, new[] { Zb, Zb + FH - 1.2 }, new[] { Zb + FH, Zb + FH + 6.4 } }) sc.Solid(Box(x - 0.5, y13 + 6.1, zz[0], x + 0.5, y13 + 7, zz[1]), "metal");
                if (!thumb)
                {
                    Opening(sc, FY, x03 + 2, x03 + 10, Z0, 15.6, new OpeningOpts { Kind = "door", Tex = p.Wall, WallMat = api.WallMat, DoorMat = p.Floor == 1 ? door : "nbrdoor" });
                    foreach (var x in new[] { x03 + 12.4, x03 + 15.8, x03 + 19.2 }) WallBox(sc, x, y13, 9.6);
                    sc.Marks["mailbox"] = P3(x03 + 15.8, y13 + 1.4, 12.2);
                    Steps(sc, x03 + 6, y13, 10, 1);
                }
                sc.Marks["door"] = P3(x03 + 6, y13 + 0.4, 9 + (p.Floor - 1) * FH);
                // the outside stair to the second-floor balcony
                double sx0 = x13 - 10, sx1 = x13 - 3.4, ytop = y13 + 7;
                sc.Group(() =>
                {
                    void Stringer(double xa, double xb, double ye = 0)
                    {
                        if (ye == 0) ye = yBot; var tt = (ye - ytop) / (yBot - ytop);
                        sc.Solid(Prism('x', new[] { P2(ytop, Zb - 2.6), P2(ye, (Zb - 2.6) * (1 - tt)), P2(ye, Zb + (1.8 - Zb) * tt), P2(ytop, Zb) }, xa, xb), "metal");
                    }
                    Stringer(sx0 - 0.7, sx0);
                    for (int s = 1; s < nst; s++) { double ya = ytop + (s - 1) * run3, zt = Zb - s * rise; sc.Solid(Box(sx0, ya, zt - 0.6, sx1, ya + run3, zt), "metal"); }
                    if (thumb) Stringer(sx1, sx1 + 0.7);
                    else
                    {
                        double tt(double y) => (y - ytop) / (yBot - 0.45 - ytop);
                        double hr(double y) => Zb + 6.4 + (7.4 - Zb - 6.4) * tt(y);
                        double sb(double y) => Zb + (1.8 - Zb) * (y - ytop) / (yBot - ytop);
                        sc.Line(new List<double[]> { P3(sx1 + 0.35, yBot - 0.45, 7.4), P3(sx1 + 0.35, ytop, Zb + 6.4) });
                        var bs = new List<double[][]>(); for (var yy = ytop + 1.6; yy < yBot - 1; yy += 1.6) bs.Add(new[] { P3(sx1 + 0.35, yy, sb(yy) - 0.6), P3(sx1 + 0.35, yy, hr(yy)) });
                        sc.Segs(bs, "rail");
                        Stringer(sx1, sx1 + 0.7, yBot - 0.9);
                        sc.Solid(Box(sx1, yBot - 0.9, 0, sx1 + 0.7, yBot, 7.4), "metal");
                    }
                });
                anchorUnit = P3(0, y13 + 3, Z0 + (p.Floor - 1) * FH + 13);
                if (extras.HasFlag(Extras.Meter) && !thumb) FrontMeter(sc, new WallFace('x', x13, 1), y13 - 4, 5.2);
            });
            anchorHome = P3(0, 0, 3 * FH + 3 + 18);
        }
        else if (p.Type == "lowrise")
        {
            double W4 = 66, D4 = 42, x04 = -W4 / 2, x14 = W4 / 2, y04 = -D4 / 2, y14 = D4 / 2; int cols4 = 6;
            fpx0 = x04; fpx1 = x14; fpy0 = y04; fpy1 = y14 + 8.2;
            frontY = y14 + 8.2; doorX = 0; frontW = 7; eave = 2;
            deferred.Add(() =>
            {
                var mineCols = p.Side == "left" ? new[] { 0, 1, 2 } : new[] { 3, 4, 5 };
                var baseMat = p.WallColor == "charcoal" ? "stone" : "w-charcoal"; var zBand = Z0 + FH - 2.4;
                var api = Mass(sc, new MassOpts
                {
                    X0 = x04, X1 = x14, Y0 = y04, Y1 = y14, Floors = 3, Roof = "flat", Color = p.WallColor, RoofMat = roof, Tex = p.Wall, DoorCol = -1, Cols = cols4, BackCols = 5, Lod = lod,
                    Glass = (f, i) => f + 1 == p.Floor && mineCols.Contains(i) ? "mine" : "glass",
                    Style = "pane", WinW = 7, WinH = 8.8, SkipWin = (f, i) => f == 0, SkipBack = (f, i) => f == 0, Skirt = false, SlabUnder = 1.4, Corners = false, Belt = false,
                    Overlay = (F, h) =>
                    {
                        // a dark ground floor under the lighter upper floors, all the way round, capped by a metal band
                        foreach (var G in new[] { F.Back, F.Left, F.Front, F.Right })
                        {
                            var side = G.Fk == 'x'; var a = side ? new[] { y04, y14 } : new[] { x04, x14 };
                            sc.Decal(G.Quad(a[0], a[1], Z0, zBand, 0.2), baseMat, G.Shade(0));
                            sc.Solid(G.Box(a[0] - (side ? 0 : 0.5), a[1] + (side ? 0 : 0.5), zBand, zBand + 1, 0, 0.5), "metal");
                        }
                    },
                });
                var FY = new WallFace('y', y14 + 0.2, 1);
                if (!thumb)
                {
                    foreach (var r in new[] { new[] { x04 + 3, -9 }, new[] { 9, x14 - 3 } }) Opening(sc, FY, r[0], r[1], 3.4, 14.6, new OpeningOpts { Tex = "smooth", WallMat = baseMat, Style = "picture", Glass = p.Floor == 1 && ((r[0] < 0) == (p.Side == "left")) ? "mine" : "glass" });
                    foreach (var G in new[] { new WallFace('x', x14 + 0.2, 1), new WallFace('x', x04 - 0.2, -1) }) Opening(sc, G, y04 + 4, y14 - 4, 3.4, 14.6, new OpeningOpts { Tex = "smooth", WallMat = baseMat, Style = "picture" });
                    Opening(sc, new WallFace('y', y04 - 0.2, -1), x04 + 6, x14 - 6, 3.4, 14.6, new OpeningOpts { Tex = "smooth", WallMat = baseMat, Style = "picture" });
                    Opening(sc, FY, -6, 6, Z0, 15.4, new OpeningOpts { Kind = "door", Tex = "smooth", WallMat = baseMat, DoorMat = "glassdoor" });
                    foreach (var x in new[] { -5.4, 5.4 }) sc.Solid(Prism('z', Ngon(x, y14 + 7, 0.7, 10), 0, zBand + 1), "metal", true);
                    sc.Solid(Box(-6.6, y14 + 0.5, zBand + 1, 6.6, y14 + 8.2, zBand + 2.2), "metal");
                }
                sc.Marks["door"] = P3(0, y14 + 0.6, 8); sc.Marks["lobby"] = P3(0, y14 + 0.6, 8);
                for (int f = 1; f < 3; f++)
                {
                    var zb = Z0 + f * FH;
                    var bs = new[] { new[] { x04 + 4, x04 + 26 }, new[] { x14 - 26, x14 - 4 } };
                    for (int side = 0; side < 2; side++)
                    {
                        var b = bs[side]; var mine = f + 1 == p.Floor && (side == 0) == (p.Side == "left");
                        sc.Solid(Box(b[0], y14, zb - 1.4, b[1], y14 + 6, zb), "stone");
                        if (!thumb)
                        {
                            sc.Decal(new WallFace('y', y14 + 6, 1).Quad(b[0], b[1], zb, zb + 5, 0.02), mine ? "minerail" : "glassrail", 0, true, "", null, true);
                            sc.Solid(Box(b[0], y14 + 5.4, zb + 5, b[1], y14 + 6.0, zb + 5.6), "metal");
                            if (mine && p.Planters) { sc.Solid(Box(b[0] + 2, y14 + 1, zb, b[0] + 7, y14 + 3, zb + 2), "paint"); sc.Solid(Box(b[0] + 2.4, y14 + 1.3, zb + 2, b[0] + 6.6, y14 + 2.7, zb + 4.2), "leaf"); }
                        }
                    }
                }
                // penthouse: set back, a terrace with a glass rail in front of it
                double Ht = api.H + 3.2, px0 = x04 + 4, px1 = x14 - 8, py0 = y04 + 4, py1 = y14 - 9, ph = FH - 2;
                sc.Solid(Box(px0, py0, Ht, px1, py1, Ht + ph), "metal");
                if (!thumb)
                {
                    var PY = new WallFace('y', py1, 1); var pg = p.Floor == 4 ? "mine" : "glass";
                    for (int i = 0; i < 5; i++) { var a = px0 + 2 + i * (px1 - px0 - 4) / 5; Opening(sc, PY, a + 1.0, a + (px1 - px0 - 4) / 5 - 1.0, Ht + 1, Ht + ph - 2.4, new OpeningOpts { Tex = "smooth", WallMat = "metal", Style = "pane", Glass = pg }); }
                    Opening(sc, new WallFace('x', px1, 1), py0 + 4, py1 - 4, Ht + 3, Ht + ph - 2.4, new OpeningOpts { Tex = "smooth", WallMat = "metal", Style = "picture", Glass = pg });
                    Opening(sc, new WallFace('x', px0, -1), py0 + 4, py1 - 4, Ht + 3, Ht + ph - 2.4, new OpeningOpts { Tex = "smooth", WallMat = "metal", Style = "picture", Glass = pg });
                    Opening(sc, new WallFace('y', py0, -1), px0 + 8, px1 - 8, Ht + 3, Ht + ph - 2.4, new OpeningOpts { Tex = "smooth", WallMat = "metal", Style = "picture", Glass = pg });
                    sc.Decal(new WallFace('y', y14 - 0.08, 1).Quad(x04 + 1, x14 - 1, Ht, Ht + 4.6, 0), "glassrail", 0, true, "", null, true);
                    sc.Solid(Box(x04 + 1, y14 - 0.7, Ht + 4.6, x14 - 1, y14 - 0.1, Ht + 5.2), "metal");
                }
                sc.Solid(Box(px0 - 1.4, py0 - 1.4, Ht + ph, px1 + 1.4, py1 + 2.6, Ht + ph + 1.4), "metal");
                sc.Decal(new List<double[]> { P3(px0, py0, Ht + ph + 1.42), P3(px1, py0, Ht + ph + 1.42), P3(px1, py1 + 1.2, Ht + ph + 1.42), P3(px0, py1 + 1.2, Ht + ph + 1.42) }, roof, 1, true, "", new double[] { 0, 0, 1 });
                if (!thumb) sc.Solid(Box(px0 + 4, py0 + 3, Ht + ph + 1.4, px0 + 14, py0 + 11, Ht + ph + 5.4), "metal");
                if (p.Solar && !thumb) sc.Marks["solar"] = SolarFlat(sc, px0 + 18, px1 - 3, py0 + 2, py1 - 2, Ht + ph + 1.4);
                anchorUnit = p.Floor == 4 ? P3((px0 + px1) / 2, py1 + 1, Ht + ph / 2) : P3(p.Side == "left" ? x04 + W4 / 4 : x14 - W4 / 4, y14 + 3, Z0 + (p.Floor - 1) * FH + 13);
            });
            anchorHome = P3(0, 0, 3 * FH + 3 + 32);
        }
        else
        {
            // tower: a colonnaded podium, a curtain-wall shaft with a corner fin, a set-back crown
            double pw = 62, pd = 50, tw = 34, td = 30, ph = 30, fh = 10.5; int N = p.Floors;
            double tx0 = -tw / 2, tx1 = tw / 2, ty0 = -pd / 2 + 4, ty1 = ty0 + td;
            fpx0 = -pw / 2; fpx1 = pw / 2; fpy0 = -pd / 2; fpy1 = pd / 2 + 6.4;
            frontY = pd / 2 + 6.4; doorX = 0; frontW = 7; eave = 1;
            deferred.Add(() =>
            {
                var wm = WallMatOf(p.Wall == "brick" ? "brick" : "smooth", p.WallColor); double Y = pd / 2, X = pw / 2; var ptex = p.Wall == "brick" ? "brick" : "smooth";
                sc.Solid(Box(-pw / 2 - 0.5, -pd / 2 - 0.5, 0, pw / 2 + 0.5, pd / 2 + 0.5, Z0), "stone");
                sc.Solid(Box(-pw / 2, -pd / 2, Z0, pw / 2, pd / 2, ph), wm);
                var pfaces = new[] { (new WallFace('y', -Y, -1), -X, X), (new WallFace('x', -X, -1), -Y, Y), (new WallFace('y', Y, 1), -X, X), (new WallFace('x', X, 1), -Y, Y) };
                if (!thumb)
                {
                    foreach (var (F, a, b) in pfaces)
                    {
                        Clad(sc, F, a, b, Z0, ph, null, ptex, p.WallColor, new CladOpts { Corners = false });
                        Opening(sc, F, a + 3, b - 3, 3.4, 12.4, new OpeningOpts { Tex = "smooth", WallMat = wm, Style = "picture" });
                        Opening(sc, F, a + 3, b - 3, 16.6, 25.4, new OpeningOpts { Tex = "smooth", WallMat = wm, Style = "pane" });
                        var sg = new List<double[][]>(); var sg2 = new List<double[][]>(); for (var x = a + 9; x < b - 3; x += 6) { sg.Add(new[] { F.P(x, 3.4, 0.2), F.P(x, 12.4, 0.2) }); sg2.Add(new[] { F.P(x, 16.6, 0.2), F.P(x, 25.4, 0.2) }); }
                        sc.Segs(sg, "mull", F.N); sc.Segs(sg2, "mull", F.N);
                    }
                    sc.Solid(Box(-pw / 2 + 1, Y, 13.6, pw / 2 - 1, Y + 6.4, 14.8), "metal");
                    foreach (var x in new double[] { -24, -12, 12, 24 }) sc.Solid(Prism('z', Ngon(x, Y + 5.6, 0.6, 10), 0, 13.6), "metal", true);
                }
                sc.Marks["door"] = P3(0, Y + 0.4, 8); sc.Marks["lobby"] = P3(0, Y + 0.4, 8);
                sc.Solid(Box(-pw / 2 - 0.6, -pd / 2 - 0.6, ph, pw / 2 + 0.6, pd / 2 + 0.6, ph + 2.2), wm);
                sc.Decal(new List<double[]> { P3(-pw / 2 + 1.4, -pd / 2 + 1.4, ph + 2.22), P3(pw / 2 - 1.4, -pd / 2 + 1.4, ph + 2.22), P3(pw / 2 - 1.4, pd / 2 - 1.4, ph + 2.22), P3(-pw / 2 + 1.4, pd / 2 - 1.4, ph + 2.22) }, "grass", 1, true, "", new double[] { 0, 0, 1 });
                if (!thumb) sc.Solid(Box(tx1 + 3, ty1 + 3, ph + 2.2, pw / 2 - 3, pd / 2 - 3, ph + 4), "leaf");
                double z0 = ph + 2.2, top = z0 + N * fh, crown = 2 * fh;
                sc.Solid(Box(tx0, ty0, z0, tx1, ty1, top), wm);
                var sf = new[] { (new WallFace('y', ty0, -1), tx0, tx1), (new WallFace('x', tx0, -1), ty0, ty1), (new WallFace('y', ty1, 1), tx0, tx1), (new WallFace('x', tx1, 1), ty0, ty1) };
                for (int f = 0; f < N; f++)
                {
                    var zb = z0 + f * fh; var mine = f + 1 == p.Floor;
                    if (thumb && !mine && f % 2 == 1) continue;
                    foreach (var (F, a, b) in sf) sc.Decal(F.Quad(a + 1.4, b - 1.4, zb + 2.6, zb + fh - 1.6, 0.08), mine && F.Sg > 0 ? "mine" : "glass", F.GlassShade(), true, "glass");
                    if (mine && p.Planters) sc.Solid(Box(tx0 + 3, ty1 + 0.14, zb, tx0 + 13, ty1 + 4, zb + 0.9), "stone");
                }
                if (!thumb)
                {
                    foreach (var (F, a, b) in sf) { var ms = new List<double[][]>(); for (var m = a + 1.4 + 3.4; m < b - 1.4; m += 3.4) ms.Add(new[] { F.P(m, z0, 0.12), F.P(m, top, 0.12) }); sc.Segs(ms, "mull", F.N); }
                    sc.Solid(Box(tx1 - 1.2, ty1, z0, tx1 + 0.6, ty1 + 1.6, top + crown + 2), "metal");
                }
                // the cap is flush on the front, where the fin rises past it
                sc.Solid(Box(tx0 - 0.6, ty0 - 0.6, top, tx1 + 0.6, ty1, top + 1.4), "metal");
                double cx0 = tx0 + 4, cx1 = tx1 - 4, cy0 = ty0 + 4, cy1 = ty1 - 4;
                sc.Solid(Box(cx0, cy0, top + 1.4, cx1, cy1, top + crown), "metal");
                if (!thumb)
                    foreach (var (F, a, b) in new[] { (new WallFace('y', cy1, 1), cx0, cx1), (new WallFace('y', cy0, -1), cx0, cx1), (new WallFace('x', cx1, 1), cy0, cy1), (new WallFace('x', cx0, -1), cy0, cy1) })
                    { var lv = new List<double[][]>(); for (var l = a + 1.6; l < b; l += 1.6) lv.Add(new[] { F.P(l, top + 1.4, 0.02), F.P(l, top + crown, 0.02) }); sc.Segs(lv, "faint", F.N); }
                sc.Solid(Box(cx0 - 0.5, cy0 - 0.5, top + crown, cx1 + 0.5, cy1 + 0.5, top + crown + 1.2), "metal");
                if (!thumb) sc.Solid(Prism('z', Ngon((cx0 + cx1) / 2, (cy0 + cy1) / 2, 0.45, 8), top + crown + 1.2, top + crown + 14), "metal", true);
                if (p.Solar && !thumb) sc.Marks["solar"] = SolarFlat(sc, -pw / 2 + 4, tx0 - 3, -pd / 2 + 4, pd / 2 - 4, ph + 2.2);
                anchorUnit = P3(0, ty1 + 2, z0 + (p.Floor - 0.5) * fh);
            });
            anchorHome = P3(0, (ty0 + ty1) / 2, ph + N * fh + 30);
        }

        // a pool in the backyard, clear of the eaves and the splash blocks
        var pool = p.Pool && t.House ? new PoolBox { Xa = -19, Xb = 19, Ya = fpy0 - 32, Yb = fpy0 - 11 } : null;
        // plot island sized to the footprint
        double mx = t.Tall ? 12 : 16, px0i = fpx0 - mx, px1i = Math.Max(fpx1, pool != null ? pool.Xb + 10 : -1e9) + mx + 2, py0i = pool != null ? pool.Ya - 10 : fpy0 - 13, py1i = Math.Max(fpy1, frontY) + (t.Condo ? 18 : 24);
        double pw2 = px1i - px0i, pd2 = py1i - py0i;
        sc.Solid(Loft(RoundRect(px0i + 10, py0i + 10, pw2 - 20, pd2 - 20, 14, 5), -26, RoundRect(px0i + 4, py0i + 4, pw2 - 8, pd2 - 8, 10, 5), -13), "rock", true);
        sc.Solid(Prism('z', RoundRect(px0i, py0i, pw2, pd2, 9, 5), -13, -3), "earth", true);
        sc.Solid(Prism('z', RoundRect(px0i, py0i, pw2, pd2, 9, 5), -3, 0), "grass", true);
        foreach (var it in sc.Items.Skip(sc.Items.Count - 3)) it.Ground = true;
        if (!thumb)
        {
            // strata seam on each straight side of the earth band
            sc.Segs(new List<double[][]> { new[] { P3(px1i, py0i + 9, -8.5), P3(px1i, py1i - 9, -8.5) } }, "faint", new double[] { 1, 0, 0 });
            sc.Segs(new List<double[][]> { new[] { P3(px0i, py0i + 9, -8.5), P3(px0i, py1i - 9, -8.5) } }, "faint", new double[] { -1, 0, 0 });
            sc.Segs(new List<double[][]> { new[] { P3(px0i + 9, py1i, -8.5), P3(px1i - 9, py1i, -8.5) } }, "faint", new double[] { 0, 1, 0 });
            sc.Segs(new List<double[][]> { new[] { P3(px0i + 9, py0i, -8.5), P3(px1i - 9, py0i, -8.5) } }, "faint", new double[] { 0, -1, 0 });
        }

        // what stands on the ground in the yard, so trees can keep clear of it
        var hedgeR = p.Hedge && !thumb ? new Rect2(px1i - 30, py1i - 12, px1i - 6, py1i - 5) : null;
        var mailX = doorX - 12; var mailR = t.House && !thumb ? new Rect2(mailX - 3.6, py1i - 13, mailX + 3.6, py1i - 4) : null;
        var obs = new List<Rect2> { new(fpx0 - eave, fpy0 - eave, fpx1 + eave, fpy1 + eave), new(doorX - frontW, fpy1, doorX + frontW, frontY + 0.5), new(doorX - 3.5, frontY, doorX + 3.5, py1i) };
        if (p.Garage != "none" && t.House) obs.Add(new Rect2(fpx0 + 2.4, fpy1 - 2, fpx0 + 2.4 + (p.Garage == "double" ? 34 : 21), py1i));
        if (hedgeR != null) obs.Add(hedgeR);
        if (mailR != null) obs.Add(mailR);
        if (p.Fence && !thumb && !t.Condo) obs.Add(new Rect2(px0i, py1i - 3.4, px1i, py1i));
        if (pool != null) obs.Add(new Rect2(pool.Xa - 1.5, pool.Ya - 1.5, pool.Xb + 11, pool.Yb + 1.5));
        if (extras.HasFlag(Extras.Stake) && !thumb) obs.Add(new Rect2(px0i + 3, py1i - 8, px0i + 9, py1i - 3)); // the survey stake's corner
        if (ladderRect != null) obs.Add(ladderRect);
        foreach (var f in deferred) f();
        // builder.js checks garageBox for a driveway before the deferred work sets it, so no driveway is drawn; kept as is.
        _ = garageBox;
        if (!thumb) for (var yy = frontY + 0.6; yy < py1i - 4; yy += 6) { var jo = JsRound(yy) % 2 != 0 ? 1.5 : 0; sc.Decal(new List<double[]> { P3(doorX - 2.5 + jo, yy, 0.15), P3(doorX + 2.5 + jo, yy, 0.15), P3(doorX + 2.5 + jo, yy + 3.4, 0.15), P3(doorX - 2.5 + jo, yy + 3.4, 0.15) }, "stone", 0, true, "", new double[] { 0, 0, 1 }); }
        obs.AddRange(sc.Ground);
        if (pool != null) { DrawPool(sc, pool, thumb); sc.Marks["pool"] = P3((pool.Xa + pool.Xb) / 2, (pool.Ya + pool.Yb) / 2, 0.5); }
        var placed = new List<(double X, double Y, double R)>();
        static double Gap(Rect2 r, double x, double y) { double dx = Math.Max(Math.Max(r.X0 - x, 0), x - r.X1), dy = Math.Max(Math.Max(r.Y0 - y, 0), y - r.Y1); return Math.Sqrt(dx * dx + dy * dy); }
        double[]? Spot(double tx, double ty, double R)
        {
            double c = R + 1.2, bd = 1e9; double[]? best = null;
            for (var x = px0i + c; x <= px1i - c; x += 1.5) for (var y = py0i + c; y <= py1i - c; y += 1.5)
            {
                var ok = obs.All(r => Gap(r, x, y) >= R + 0.5) && placed.All(q => Math.Sqrt((q.X - x) * (q.X - x) + (q.Y - y) * (q.Y - y)) >= q.R + R + 1);
                if (!ok) continue;
                var dd = Math.Sqrt((x - tx) * (x - tx) + (y - ty) * (y - ty));
                if (dd < bd) { bd = dd; best = new[] { x, y }; }
            }
            return best;
        }
        var treeSpots = new[] { (px0i + 11, py1i - 12, 'c'), (px1i - 11, py0i + 10, 'r'), (px0i + 12, py0i + 11, 'c') };
        int nt = thumb ? Math.Min(1, p.Trees) : p.Trees; var s0 = t.Tall ? 1.1 : 0.95; var trees = new List<(double X, double Y, double S, char Kind)>();
        foreach (var sp in treeSpots.Take(nt))
        {
            foreach (var s in new[] { s0, s0 * 0.82, s0 * 0.68 })
            {
                var R = (sp.Item3 == 'r' ? 9 : 8.5) * s; var at = Spot(sp.Item1, sp.Item2, R);
                if (at == null) continue;
                placed.Add((at[0], at[1], R)); trees.Add((at[0], at[1], s, sp.Item3));
                break;
            }
        }
        foreach (var tr in trees) { if (tr.Kind == 'r') RoundTree(sc, tr.X, tr.Y, tr.S); else Conifer(sc, tr.X, tr.Y, tr.S); }
        if (trees.Count > 0) sc.Marks["tree"] = P3(trees[0].X, trees[0].Y, (trees[0].Kind == 'r' ? 26 : 29) * trees[0].S);

        if (!thumb)
        {
            if (mailR != null) { MailboxPost(sc, mailX, py1i - 8.5); sc.Marks["mailbox"] = P3(mailX, py1i - 8.5, 18.4); }
            if (hedgeR != null) { sc.Solid(Box(hedgeR.X0, hedgeR.Y0, 0, hedgeR.X1, hedgeR.Y1, 6.5), "leaf"); sc.Marks["hedge"] = P3((hedgeR.X0 + hedgeR.X1) / 2, (hedgeR.Y0 + hedgeR.Y1) / 2, 6.5); }
            if (p.Fence)
            {
                double yF = py1i - 2.5; var iron = fenceMat == "metal";
                foreach (var r in new[] { new[] { px0i + 5, doorX - 5 }, new[] { doorX + 5, px1i - 5 } })
                {
                    if (r[1] - r[0] < 4) continue;
                    var n = Math.Max(1, (int)JsRound((r[1] - r[0]) / 7)); var xs2 = new List<double>();
                    for (int i = 0; i <= n; i++) xs2.Add(r[0] + (r[1] - r[0]) * i / n);
                    sc.Group(() =>
                    {
                        foreach (var x in xs2) sc.Solid(Box(x - 0.6, yF - 0.6, 0, x + 0.6, yF + 0.6, iron ? 7.4 : 6.4), iron ? "metal" : "trim");
                        for (int j = 0; j < n; j++)
                        {
                            double xa = xs2[j] + 0.6, xb = xs2[j + 1] - 0.6;
                            if (iron) Railing(sc, new[] { P2(xa, yF), P2(xb, yF) }, 0.8, 6.8, "metal", 1.1, postA: false, postB: false);
                            else { sc.Solid(Box(xa, yF - 0.35, 4.4, xb, yF + 0.35, 5.2), "trim"); sc.Solid(Box(xa, yF - 0.35, 1.6, xb, yF + 0.35, 2.4), "trim"); }
                        }
                    });
                    sc.Marks["fence"] = P3((r[0] + r[1]) / 2, yF, 6.4);
                }
            }
            if (extras.HasFlag(Extras.Stake)) SurveyStake(sc, px0i + 6, py1i - 5.5);
        }

        sc.Anchor.Home = anchorHome; sc.Anchor.Unit = anchorUnit;
        if (anchorUnit != null) sc.Marks["unit"] = anchorUnit;
        if (!sc.Marks.ContainsKey("door")) sc.Marks["door"] = P3(doorX, fpy1, 8);
        sc.Shadow = new ShadowSpec { C = P3((px0i + px1i) / 2, (py0i + py1i) / 2, -48), Rx = (pw2 + pd2) * 0.27 };
        return sc;
    }
}
