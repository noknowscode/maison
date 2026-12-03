using static Hearth.Core.Iso.IsoMath;

namespace Hearth.Core.Iso;

/// <summary>Parts that are not in builder.js: the places Hearth's beacons sit on.</summary>
[Flags]
public enum Extras { None = 0, Meter = 1, Stake = 2, Ladder = 4, All = Meter | Stake | Ladder }

internal static partial class Builder
{
    /// <summary>An electric meter on a wall face: a base plate, a glass dome and a conduit down to grade.</summary>
    static void FrontMeter(Scene sc, WallFace F, double u, double z, double hw = 1.0, double h = 3.0)
    {
        sc.Group(() =>
        {
            sc.Solid(F.Box(u - 0.25, u + 0.25, 0.6, z, 0.02, 0.5), "metal");
            sc.Solid(F.Box(u - hw, u + hw, z, z + h, 0.02, 0.6), "metal");
            var zc = z + h * 0.55; double a = F.At + F.Sg * 0.6, b = F.At + F.Sg * 1.3;
            var ring = Ngon(u, zc, Math.Min(hw, h / 2) * 0.72, 10);
            sc.Solid(F.Fk == 'y' ? Prism('y', ring, Math.Min(a, b), Math.Max(a, b)) : Prism('x', ring, Math.Min(a, b), Math.Max(a, b)), "glass", true);
        });
        sc.Marks["meter"] = F.P(u, z + h + 0.4, 1.0);
    }

    /// <summary>A ladder leaning on a side wall (x faces): two slanted rails and the rungs between them.</summary>
    static void Ladder(Scene sc, WallFace F, double u, double top, double reach = 5)
    {
        double hw = 1.15, t = 0.55; var s = F.Sg;
        double foot = F.At + s * reach, head = F.At + s * 0.2;
        sc.Group(() =>
        {
            foreach (var y in new[] { u - hw, u + hw })
            {
                var prof = new[] { P2(foot, 0), P2(foot + s * t, 0), P2(head + s * t, top), P2(head, top) };
                if (s < 0) Array.Reverse(prof);
                sc.Solid(Prism('y', prof, y - 0.22, y + 0.22), "wood");
            }
            var rungs = new List<double[][]>();
            for (var z = 1.6; z < top - 0.8; z += 2.3) { var x = foot + (head - foot) * z / top + s * t / 2; rungs.Add(new[] { P3(x, u - hw + 0.22, z), P3(x, u + hw - 0.22, z) }); }
            sc.Segs(rungs, "rail");
        });
        sc.Marks["ladder"] = P3(head + s * 0.3, u, top + 0.6);
    }

    /// <summary>Survey stake at the lot corner: a short post with a marker ribbon.</summary>
    static void SurveyStake(Scene sc, double x, double y)
    {
        sc.Group(() =>
        {
            sc.Solid(Box(x - 0.4, y - 0.4, 0, x + 0.4, y + 0.4, 6.0), "wood");
            sc.Solid(Box(x - 0.45, y - 0.45, 4.2, x + 0.45, y + 0.45, 5.2), "paint");
        });
        sc.Marks["stake"] = P3(x, y, 6.6);
    }

    /// <summary>Meter between the side windows (or low at the front where a gable-end chimney takes the middle) and a ladder at the back of the right wall.</summary>
    static void HouseExtras(Scene sc, double x0, double x1, double y0, double y1, double gw, bool gableChim, MassApi api, Extras extras)
    {
        var FR = new WallFace('x', x1, 1);
        if (extras.HasFlag(Extras.Meter))
        {
            if (gableChim) FrontMeter(sc, FR, y1 - 3.2, 3.7, 0.9, 1.3);
            else FrontMeter(sc, FR, 0, 6.2, 1.0, 3.2);
        }
        if (extras.HasFlag(Extras.Ladder)) Ladder(sc, FR, gableChim ? y0 + 1.1 : y0 + 1.6, Math.Min(13.5, api.EaveZ - 3.6));
        _ = (x0, gw);
    }
}
