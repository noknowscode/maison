namespace Maison.Services;

/// <summary>Verification only (Debug builds, MAISON_PROFILE set): the six test homes from the spec, each with a few months of history
/// so scores, caps and the Next card have something to show. Never used in normal runs.</summary>
public static class DemoProfiles
{
    public static MaisonState? FromEnvironment(DateOnly today)
    {
#if DEBUG
        var name = Environment.GetEnvironmentVariable("MAISON_PROFILE");
        if (string.IsNullOrEmpty(name)) return null;
        var since = today.AddDays(-120);
        Home home = name switch
        {
            "pool" => new() { Look = new HomeParams { Type = "bungalow", Roof = "hip", Garage = "single", Porch = "porch", Pool = true, Chimney = true, Fence = true, Wall = "brick", WallColor = "clay", Trees = 2 }, Name = "Chez nous" },
            "condo" => new() { Look = new HomeParams { Type = "lowrise", Floor = 3, Side = "left", Wall = "brick", WallColor = "buff" }, Heating = Heating.Baseboard, PowerSource = PowerSource.Connected, Name = "Le nid" },
            "renter" => new() { Look = new HomeParams { Type = "storey2", Roof = "hip", Wall = "brick", WallColor = "clay", Chimney = true }, Tenure = Tenure.Rent, Heating = Heating.Gas },
            "plex" => new() { Look = new HomeParams { Type = "plex", Floor = 2, Wall = "brick", WallColor = "charcoal", Fence = true }, Heating = Heating.Baseboard },
            "nochimney" => new() { Look = new HomeParams { Type = "cottage", Roof = "gable", Chimney = false, Wall = "boards", WallColor = "butter", Hedge = true }, Heating = Heating.ElectricFurnace },
            _ => new() { Look = new HomeParams { Type = "storey2", Roof = "gable", Solar = true, Garage = "double", Wall = "smooth", WallColor = "fog" }, Heating = Heating.HeatPump },
        };
        home = home with { Since = since };
        var (items, _) = Seed.Apply(home, ImmutableArray<Item>.Empty, since);
        var s = new MaisonState { Home = home, Items = items };
        // a little history: some care done, some not; readings; a set-aside; a project under way
        foreach (var c in s.Items.OfType<CareItem>().Where(c => c.EveryDays is <= 90).Take(3)) s = Actions.MarkDone(s, c.Id, today.AddDays(-(c.EveryDays ?? 30) - 9));
        foreach (var c in s.Items.OfType<CareItem>().Skip(3).Take(3)) s = Actions.MarkDone(s, c.Id, today.AddDays(-12));
        if (s.Items.OfType<MeterItem>().Any())
        {
            // two readings ten days apart, a little under the monthly budget, so the demo home isn't over budget by accident
            var perDay = s.Items.OfType<UsageItem>().FirstOrDefault() is { BudgetKwh: > 0 } u ? u.BudgetKwh / 30.4 : 20;
            s = Actions.LogReading(s, today.AddDays(-19), 48210);
            s = Actions.LogReading(s, today.AddDays(-9), 48210 + (int)Math.Round(perDay * 10 * 0.9));
        }
        if (home.PowerSource == PowerSource.Connected) s = Actions.Do(s, "power.usage", i => i is UsageItem u ? u with { Daily = Simulate.Daily(home, u.BudgetKwh, today) } : i);
        if (s.Items.OfType<SetAsideItem>().FirstOrDefault() is { } t) s = Actions.SetAside(s, t.Id, Scoring.ExpectedAside(t, today) * 0.8m);
        // bills kept up to date, with one coming due in three days
        foreach (var b in s.Items.OfType<BillItem>().Where(b => b.Domain == Domain.Bills).ToList()) s = Actions.MarkPaid(s, b.Id, today.AddDays(-6));
        foreach (var b in s.Items.OfType<BillItem>().Where(b => b.Domain == Domain.Bills).Take(1)) s = s.Replace(b with { Due = today.AddDays(3) });
        var id = Actions.NewId(s, "projects", out s);
        s = Actions.Upsert(s, new ProjectItem
        {
            Id = id, Name = "Repaint the hallway", Domain = Domain.Projects, Size = ProjectSize.Medium, Started = today.AddDays(-40), Target = today.AddDays(22),
            Steps = ImmutableArray.Create(new Step("a", "Buy paint", today.AddDays(-30)), new Step("b", "Patch the walls"), new Step("c", "Prime"), new Step("d", "Two coats")),
        });
        return s;
#else
        return null;
#endif
    }
}
