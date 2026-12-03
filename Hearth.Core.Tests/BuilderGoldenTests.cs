using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hearth.Core.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests;

/// <summary>The C# builder must draw what builder.js draws: same paths, same classes, same order, coordinates within rounding.</summary>
public class BuilderGoldenTests
{
    readonly ITestOutputHelper _out;
    public BuilderGoldenTests(ITestOutputHelper output) => _out = output;

    static readonly Regex Tok = new(@"[MLZahv]|-?\d+(?:\.\d+)?", RegexOptions.Compiled);

    static HomeParams ParamsOf(JsonElement p) => new()
    {
        Type = p.GetProperty("type").GetString()!, Roof = p.GetProperty("roof").GetString()!, Garage = p.GetProperty("garage").GetString()!, Porch = p.GetProperty("porch").GetString()!,
        Wall = p.GetProperty("wall").GetString()!, WallColor = p.GetProperty("wallColor").GetString()!, RoofColor = p.GetProperty("roofColor").GetString()!, Door = p.GetProperty("door").GetString()!,
        Chimney = p.GetProperty("chimney").GetBoolean(), Solar = p.GetProperty("solar").GetBoolean(), Fence = p.GetProperty("fence").GetBoolean(), Hedge = p.GetProperty("hedge").GetBoolean(),
        Pool = p.GetProperty("pool").GetBoolean(), Trees = p.GetProperty("trees").GetInt32(), Unit = p.GetProperty("unit").GetInt32(), Floor = p.GetProperty("floor").GetInt32(),
        Floors = p.GetProperty("floors").GetInt32(), Side = p.GetProperty("side").GetString()!, Planters = p.GetProperty("planters").GetBoolean(),
    };

    /// <summary>Compare two path strings token by token; numbers may differ by one rounding step.</summary>
    static bool Same(string a, string b, out string why)
    {
        var ta = Tok.Matches(a).Select(m => m.Value).ToList(); var tb = Tok.Matches(b).Select(m => m.Value).ToList();
        why = "";
        if (ta.Count != tb.Count) { why = $"token count {ta.Count} vs {tb.Count}"; return false; }
        for (int i = 0; i < ta.Count; i++)
        {
            bool na = double.TryParse(ta[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var va);
            bool nb = double.TryParse(tb[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vb);
            if (na != nb || (!na && ta[i] != tb[i]) || (na && Math.Abs(va - vb) > 0.15)) { why = $"token {i}: {ta[i]} vs {tb[i]}"; return false; }
        }
        return true;
    }

    [Fact]
    public void RendersLikeBuilderJs()
    {
        using var fs = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Golden", "cases.json.gz"));
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var doc = JsonDocument.Parse(gz);
        int cases = 0, exact = 0, total = 0, matched = 0; var failures = new List<string>();
        foreach (var c in doc.RootElement.EnumerateArray())
        {
            cases++;
            var p = ParamsOf(c.GetProperty("p")); var lod = c.GetProperty("lod").ValueKind == JsonValueKind.Null ? null : c.GetProperty("lod").GetString();
            double az = c.GetProperty("az").GetDouble(), el = c.GetProperty("el").GetDouble();
            var frame = lod == "thumb" ? new double[] { 4, 5, 70, 54 } : new double[] { 0, 0, 390, 400 };
            var r = HomeBuilder.Render(HomeBuilder.Build(p, lod), frame, lod == "thumb" ? null : new RenderOptions { Az = az, El = el });
            var exp = c.GetProperty("paths").EnumerateArray().Select(x => (cls: x[0].GetString()!, d: x[1].GetString()!)).ToList();
            var got = r.Paths.Select(o => (cls: o.Cls, d: o.ToSvg())).ToList();
            total += exp.Count;
            bool all = exp.Count == got.Count;
            int n = Math.Min(exp.Count, got.Count), ok = 0; string? first = null;
            for (int i = 0; i < n; i++)
            {
                var why = "class";
                if (exp[i].cls == got[i].cls && Same(exp[i].d, got[i].d, out why)) ok++;
                else { all = false; first ??= $"#{i} js[{exp[i].cls}] cs[{got[i].cls}] {why}"; }
            }
            matched += ok;
            if (all) exact++;
            else failures.Add($"{p.Type}/{p.Roof}/{p.Garage}/{p.Porch}/{p.Wall} lod={lod} az={az} el={el}: {ok}/{exp.Count} (cs {got.Count}) first: {first}");
        }
        _out.WriteLine($"cases {cases}, exact {exact}, paths {matched}/{total}");
        foreach (var f in failures.Take(25)) _out.WriteLine(f);
        Assert.True(failures.Count == 0, $"{failures.Count} of {cases} cases differ; first: {failures.FirstOrDefault()}");
    }
}
