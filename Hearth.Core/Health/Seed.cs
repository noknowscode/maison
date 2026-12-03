using System.Collections.Immutable;

namespace Hearth.Core.Health;

public sealed record SeedChange(IReadOnlyList<Item> Added, IReadOnlyList<Item> Removed, IReadOnlyList<Item> Kept);

/// <summary>Turns onboarding answers into the items Hearth watches (the "What onboarding creates" table), and keeps your history when the home changes.</summary>
public static class Seed
{
    static readonly MonthDay[] Gutters = { new(5, 31), new(11, 15) };

    static DateOnly NextDay(DateOnly today, int day) { var d = new DateOnly(today.Year, today.Month, Math.Min(day, DateTime.DaysInMonth(today.Year, today.Month))); return d > today ? d : d.AddMonths(1); }
    static DateOnly NextDate(DateOnly today, int month, int day) { var d = new DateOnly(today.Year, month, day); return d > today ? d : d.AddYears(1); }

    /// <summary>Typical amounts by home type, used until you set yours (marked as estimates).</summary>
    static decimal ByType(Home h, decimal house, decimal townhouse, decimal plex, decimal condo) => h.IsCondo ? condo : h.Look.Type switch { "townhouse" => townhouse, "plex" => plex, _ => house };

    public static double BudgetKwh(Home h)
    {
        var heat = h.Heating switch { Heating.Baseboard => 1700, Heating.ElectricFurnace => 1500, Heating.HeatPump => 1100, Heating.Wood => 900, _ => 700 };
        var scale = h.IsCondo ? 0.45 : h.Look.Type switch { "townhouse" => 0.75, "plex" => 0.6, "bungalow" => 0.9, _ => 1.0 };
        return Math.Round(heat * scale / 10) * 10;
    }

    /// <summary>Every item this home should have, with stable ids tied to the part or answer that creates it.</summary>
    public static List<Item> Templates(Home h, DateOnly today)
    {
        var p = Iso.HomeOptions.Normalize(h.Look); var t = h.Type; var own = h.Owns; var ext = own && !t.Condo; // exterior care belongs to owners of a house, townhouse or plex
        var list = new List<Item>();
        CareItem Care(string id, string name, string noun, string part, string? mark, Stakes st, int? every = null, MonthDay[]? windows = null, int? from = null, int? to = null) => new()
        {
            Id = "care." + id, Name = name, Noun = noun, Domain = Domain.Care, Part = part, Mark = mark, Seeded = true, Stakes = st, EveryDays = every,
            Windows = windows?.ToImmutableArray() ?? ImmutableArray<MonthDay>.Empty, SeasonFrom = from, SeasonTo = to, Started = today,
        };
        BillItem Bill(string id, string name, string noun, string part, decimal amount, DateOnly due, Domain d = Domain.Bills, int every = 1) => new()
        {
            Id = (d == Domain.Taxes ? "taxes." : "bills.") + id, Name = name, Noun = noun, Domain = d, Part = part, Seeded = true, Estimated = true, Amount = amount, Due = due, EveryMonths = every,
        };

        // ---------- power ----------
        list.Add(new UsageItem { Id = "power.usage", Name = "Power use", Noun = "power use", Domain = Domain.Power, Part = h.PowerSource == PowerSource.Connected ? "Connected account" : "Meter", Seeded = true, BudgetKwh = BudgetKwh(h) });
        if (h.PowerSource == PowerSource.Meter) list.Add(new MeterItem { Id = "power.meter", Name = "Meter reading", Noun = "the meter reading", Domain = Domain.Power, Part = "Meter", Seeded = true });
        if (p.Solar) list.Add(new SolarItem { Id = "power.solar", Name = "Solar output", Noun = "solar output", Domain = Domain.Power, Part = "Solar", Mark = "solar", Seeded = true });

        // ---------- bills ----------
        list.Add(Bill("hydro", "Hydro-Québec", "the Hydro-Québec bill", "Every home", ByType(h, 180, 140, 110, 90), NextDay(today, 15)));
        if (own)
        {
            list.Add(Bill("insurance", "Home insurance", "the home insurance", "Own", ByType(h, 110, 95, 140, 45), NextDay(today, 1)));
            if (h.Mortgage) list.Add(Bill("mortgage", "Mortgage", "the mortgage payment", "Mortgage", ByType(h, 1900, 1700, 2200, 1500), NextDay(today, 1)));
            if (t.Condo) list.Add(Bill("condofees", "Condo fees", "the condo fees", "Condo", 380, NextDay(today, 1)));
        }
        else
        {
            list.Add(Bill("rent", "Rent", "rent", "Rent", ByType(h, 2400, 2000, 1500, 1700), NextDay(today, 1)));
            list.Add(Bill("contents", "Contents insurance", "the contents insurance", "Rent", 25, NextDay(today, 1)));
        }

        // ---------- taxes (owners) ----------
        if (own)
        {
            var mar = new DateOnly(today.Year, 3, 1); var jun = new DateOnly(today.Year, 6, 1);
            var last = today >= jun ? jun : today >= mar ? mar : new DateOnly(today.Year - 1, 6, 1);
            list.Add(new SetAsideItem { Id = "taxes.municipal", Name = "Municipal tax", Noun = "the tax set-aside", Domain = Domain.Taxes, Part = "Own", Mark = "stake", Seeded = true, Estimated = true, Yearly = ByType(h, 4200, 3400, 5200, 2600), LastInstalment = last });
            list.Add(Bill("school", "School tax", "the school tax", "Own", ByType(h, 380, 300, 420, 220), NextDate(today, 9, 30), Domain.Taxes, 12) with { Mark = "stake" });
            var year = today.Month >= 5 ? today.Year : today.Year - 1;
            foreach (var (id, name) in new[] { ("t4", "T4 slip"), ("rl1", "RL-1 slip"), ("receipts", "Receipts") })
                list.Add(new SlipItem { Id = "taxes.slip." + id, Name = name, Noun = "the " + name, Domain = Domain.Taxes, Part = "Own", Mark = "stake", Seeded = true, TaxYear = year });
        }

        // ---------- care ----------
        list.Add(Care("alarms", "Smoke and CO alarms", "the smoke and CO alarm test", "Every home", "door", Stakes.Safety, every: 30));
        if (ext) list.Add(Care("tap", "Outdoor tap shut-off", "the outdoor tap shut-off", t.Key == "plex" ? "Plex" : t.Label, "door", Stakes.Costly, windows: new[] { new MonthDay(11, 1) }));
        if (ext && p.Type == "plex") list.Add(Care("stairs", "Stair and balcony check", "the stair and balcony check", "Plex", "door", Stakes.Safety, every: 365));
        if (ext && p.Roof is "gable" or "hip")
        {
            var roof = p.Roof == "gable" ? "Gable roof" : "Hip roof";
            list.Add(Care("gutters", "Clean the gutters", "the gutters", roof, "gutter", Stakes.Costly, windows: Gutters));
            list.Add(Care("roof", "Roof check", "the roof check", roof, "gutter", Stakes.Costly, every: 365));
        }
        if (ext && p.Roof == "flat")
        {
            list.Add(Care("drains", "Clear drains and scuppers", "the roof drains", "Flat roof", "gutter", Stakes.Costly, windows: Gutters));
            list.Add(Care("membrane", "Membrane check", "the membrane check", "Flat roof", "gutter", Stakes.Costly, every: 365));
        }
        if (own && p.Chimney && !t.Condo) list.Add(Care("chimney", "Chimney sweep", "the chimney sweep", "Chimney", "chimney", Stakes.Safety, windows: new[] { new MonthDay(10, 1) }));
        if (ext && p.Garage != "none") list.Add(Care("garage", "Garage door test", "the garage door test", "Garage", "garage", Stakes.Safety, every: 182));
        if (ext && p.Porch == "porch")
        {
            list.Add(Care("porch", "Deck and railing check", "the deck and railing check", "Porch", "porch", Stakes.Costly, every: 365));
            list.Add(Care("porch.stain", "Stain the deck", "the deck stain", "Porch", "porch", Stakes.Costly, every: 730));
        }
        if (ext && p.Fence) list.Add(t.Key is "townhouse" or "plex"
            ? Care("fence", "Fence rust touch-up", "the fence touch-up", "Fence", "fence", Stakes.Minor, every: 365)
            : Care("fence", "Fence check", "the fence check", "Fence", "fence", Stakes.Minor, every: 365));
        if (ext && p.Hedge) list.Add(Care("hedge", "Trim the hedge", "the hedge", "Hedge", "hedge", Stakes.Minor, every: 42, from: 5, to: 9));
        if (ext && p.Trees > 0) list.Add(Care("trees", "Prune and inspect trees", "the trees", "Trees", "tree", Stakes.Minor, every: 365));
        if (own && p.Solar) list.Add(Care("solar", "Panel check", "the panel check", "Solar", "solar", Stakes.Minor, every: 365));
        if (ext && p.Pool)
        {
            list.Add(Care("pool.test", "Pool water test", "the pool water test", "Pool", "pool", Stakes.Costly, every: 7, from: 5, to: 9));
            list.Add(Care("pool.filter", "Pool filter clean", "the pool filter", "Pool", "pool", Stakes.Costly, every: 30, from: 5, to: 9));
            list.Add(Care("pool.open", "Open the pool", "opening the pool", "Pool", "pool", Stakes.Costly, windows: new[] { new MonthDay(5, 31) }));
            list.Add(Care("pool.close", "Close the pool", "closing the pool", "Pool", "pool", Stakes.Costly, windows: new[] { new MonthDay(10, 15) }));
        }
        if (ext) list.Add(p.Wall is "siding" or "boards"
            ? Care("walls", "Caulking and paint check", "the caulking and paint check", "Walls: " + p.Wall, "door", Stakes.Minor, every: 365)
            : Care("walls", "Mortar and crack check", "the mortar and crack check", "Walls: " + (p.Wall == "smooth" ? "render" : p.Wall), "door", Stakes.Minor, every: 365));
        switch (h.Heating)
        {
            case Heating.ElectricFurnace or Heating.HeatPump:
                list.Add(Care("heat.filter", h.Heating == Heating.HeatPump ? "Heat pump filter" : "Furnace filter", h.Heating == Heating.HeatPump ? "the heat pump filter" : "the furnace filter", "Heating: " + (h.Heating == Heating.HeatPump ? "heat pump" : "furnace"), "meter", Stakes.Costly, every: 90));
                break;
            case Heating.Gas or Heating.Oil when own:
                list.Add(Care("heat.service", (h.Heating == Heating.Gas ? "Gas" : "Oil") + " furnace service", "the furnace service", "Heating: " + (h.Heating == Heating.Gas ? "gas" : "oil"), "meter", Stakes.Safety, every: 365));
                break;
            // a wood stove's flue is swept with the chimney when the house has one
            case Heating.Wood when own && !(p.Chimney && !t.Condo):
                list.Add(Care("heat.stove", "Sweep the stove pipe", "the stove pipe", "Heating: wood", "door", Stakes.Safety, every: 365));
                break;
        }
        return list;
    }

    /// <summary>An untouched item takes the template's values but keeps its own clock and due date.</summary>
    static Item Refresh(Item tmpl, Item have) => (tmpl, have) switch
    {
        (CareItem tc, CareItem hc) => tc with { Started = hc.Started },
        (BillItem tb, BillItem hb) => tb with { Due = hb.Due },
        (SetAsideItem ts, SetAsideItem hs) => ts with { LastInstalment = hs.LastInstalment },
        _ => tmpl,
    };

    /// <summary>Has the item any history worth keeping when its part is gone?</summary>
    public static bool Touched(Item i) => i.Edited || i switch
    {
        CareItem c => c.Last != null,
        BillItem b => b.PaidOn != null || b.Autopay,
        MeterItem m => m.Readings.Length > 0,
        SetAsideItem s => s.SetAside != null,
        SlipItem s => s.Received,
        UsageItem u => u.Daily.Length > 0 || !u.BudgetEstimated,
        SolarItem s => s.Months.Length > 0,
        _ => false,
    };

    /// <summary>Re-seed after the home changes: items for added parts appear, untouched items for removed parts go, touched ones stay flagged.</summary>
    public static (ImmutableArray<Item> Items, SeedChange Change) Apply(Home h, ImmutableArray<Item> current, DateOnly today)
    {
        var want = Templates(h, today);
        var byId = current.IsDefault ? new Dictionary<string, Item>() : current.ToDictionary(i => i.Id);
        var outList = new List<Item>(); var added = new List<Item>(); var removed = new List<Item>(); var kept = new List<Item>();
        foreach (var tmpl in want)
        {
            if (byId.TryGetValue(tmpl.Id, out var have))
            {
                // keep your dates, amounts and steps; refresh what the home decides (part, mark, cadence for untouched items)
                var keep = have with { Part = tmpl.Part, Mark = tmpl.Mark, Orphan = false };
                if (!Touched(have) && have.GetType() == tmpl.GetType()) keep = Refresh(tmpl, have);
                outList.Add(keep);
            }
            else { outList.Add(tmpl); added.Add(tmpl); }
        }
        var wanted = want.Select(w => w.Id).ToHashSet();
        foreach (var i in current.IsDefault ? Enumerable.Empty<Item>() : current)
        {
            if (wanted.Contains(i.Id)) continue;
            if (!i.Seeded) { outList.Add(i); continue; }
            if (Touched(i)) { outList.Add(i with { Orphan = true }); kept.Add(i); }
            else removed.Add(i);
        }
        return (outList.ToImmutableArray(), new SeedChange(added, removed, kept));
    }
}
