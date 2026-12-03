using System.Collections.Immutable;
using System.Text.Json;
using Maison.Core.Health;
using Maison.Core.Iso;
using Xunit;

namespace Maison.Core.Tests;

public class JsonTests
{
    [Fact]
    public void State_round_trips_through_json()
    {
        var today = new DateOnly(2026, 12, 2);
        var h = new Home { Look = new HomeParams { Type = "bungalow", Pool = true }, Heating = Heating.HeatPump, Since = today };
        var (items, _) = Seed.Apply(h, ImmutableArray<Item>.Empty, today);
        var s = new MaisonState { Home = h, Items = items, Counts = ImmutableDictionary<Domain, Weighting>.Empty.Add(Domain.Care, Weighting.More) };
        s = Actions.LogReading(s, today, 1234.5);
        var json = JsonSerializer.Serialize(s, MaisonJson.Default.MaisonState);
        var back = JsonSerializer.Deserialize(json, MaisonJson.Default.MaisonState)!;
        Assert.Equal(s.Items.Length, back.Items.Length);
        Assert.Equal(Weighting.More, back.CountOf(Domain.Care));
        Assert.Equal(Scoring.Evaluate(s, today).Score, Scoring.Evaluate(back, today).Score);
        Assert.Contains(back.Items, i => i is CareItem { Id: "care.pool.test", SeasonFrom: 5 });
        Assert.Equal(1234.5, back.Items.OfType<MeterItem>().Single().Readings.Single().Kwh);
    }
}
