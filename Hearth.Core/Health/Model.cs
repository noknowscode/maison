using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Hearth.Core.Iso;

namespace Hearth.Core.Health;

public enum Domain { Power, Bills, Taxes, Care, Projects }
public enum Stakes { Minor = 1, Costly = 2, Safety = 3 }
public enum Weighting { Less, Auto, More }
public enum Tenure { Own, Rent }
public enum Heating { Baseboard, HeatPump, ElectricFurnace, Gas, Oil, Wood }
public enum PowerSource { Meter, Connected }
public enum ProjectSize { Small, Medium, Big }

/// <summary>Everything onboarding asks: how the home looks plus how you live there.</summary>
public sealed record Home
{
    public HomeParams Look { get; init; } = new();
    public string Name { get; init; } = "Home";
    public Tenure Tenure { get; init; } = Tenure.Own;
    public bool Mortgage { get; init; } = true;
    public Heating Heating { get; init; } = Heating.Baseboard;
    public PowerSource PowerSource { get; init; } = PowerSource.Meter;
    public DateOnly Since { get; init; }

    public HomeType Type => HomeOptions.TypeOf(Look.Type);
    public bool IsCondo => Type.Condo;
    public bool Owns => Tenure == Tenure.Own;
}

/// <summary>A month and day that recurs every year ("by Nov 1").</summary>
public sealed record MonthDay(int Month, int Day)
{
    public DateOnly In(int year) => new(year, Month, Math.Min(Day, DateTime.DaysInMonth(year, Month)));
    public override string ToString() => new DateOnly(2001, Month, Day).ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record Step(string Id, string Text, DateOnly? Done = null);
public sealed record Reading(DateOnly On, double Kwh);
public sealed record DayUse(DateOnly On, double Kwh);

/// <summary>One thing Hearth watches. Seeded items carry the part that created them (Part) and a stable id built from it.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(BillItem), "bill")]
[JsonDerivedType(typeof(CareItem), "care")]
[JsonDerivedType(typeof(ProjectItem), "project")]
[JsonDerivedType(typeof(SetAsideItem), "setaside")]
[JsonDerivedType(typeof(SlipItem), "slip")]
[JsonDerivedType(typeof(UsageItem), "usage")]
[JsonDerivedType(typeof(MeterItem), "meter")]
[JsonDerivedType(typeof(SolarItem), "solar")]
public abstract record Item
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>How a sentence names it ("the furnace filter", "the Hydro-Québec bill"); defaults from Name.</summary>
    public string? Noun { get; init; }
    public Domain Domain { get; init; }
    /// <summary>The home part or answer that created it, for the reveal ("Chimney") and for beacons (a builder mark key).</summary>
    public string? Part { get; init; }
    public string? Mark { get; init; }
    public bool Seeded { get; init; }
    /// <summary>You changed it, so re-seeding never removes it silently.</summary>
    public bool Edited { get; init; }
    /// <summary>A seeded item whose part is gone but which you edited: kept, flagged.</summary>
    public bool Orphan { get; init; }
    /// <summary>Hearth filled the amount or date with a typical value until you set yours.</summary>
    public bool Estimated { get; init; }
}

public sealed record BillItem : Item
{
    public decimal Amount { get; init; }
    public int EveryMonths { get; init; } = 1;
    public DateOnly Due { get; init; }
    public bool Autopay { get; init; }
    public DateOnly? PaidOn { get; init; }
}

public sealed record CareItem : Item
{
    public Stakes Stakes { get; init; } = Stakes.Minor;
    /// <summary>Repeat every N days (from the last time it was done)...</summary>
    public int? EveryDays { get; init; }
    /// <summary>...or by fixed dates each year ("by Nov 1").</summary>
    public ImmutableArray<MonthDay> Windows { get; init; } = ImmutableArray<MonthDay>.Empty;
    /// <summary>Only counted between these months, inclusive (pool season May to September).</summary>
    public int? SeasonFrom { get; init; }
    public int? SeasonTo { get; init; }
    public DateOnly? Last { get; init; }
    /// <summary>When Hearth started counting; a seeded task is never overdue on day one.</summary>
    public DateOnly Started { get; init; }
}

public sealed record ProjectItem : Item
{
    public ProjectSize Size { get; init; } = ProjectSize.Medium;
    public DateOnly Started { get; init; }
    public DateOnly? Target { get; init; }
    public ImmutableArray<Step> Steps { get; init; } = ImmutableArray<Step>.Empty;
    public int Done => Steps.Count(s => s.Done != null);
    public bool Finished => Steps.Length > 0 && Done == Steps.Length;
}

/// <summary>Money put aside for the municipal tax, against what should be there by now.</summary>
public sealed record SetAsideItem : Item
{
    public decimal Yearly { get; init; }
    /// <summary>Null until you say how much you have aside: unknown is not scored.</summary>
    public decimal? SetAside { get; init; }
    public DateOnly LastInstalment { get; init; }
}

public sealed record SlipItem : Item
{
    public bool Received { get; init; }
    public int TaxYear { get; init; }
}

public sealed record UsageItem : Item
{
    public double BudgetKwh { get; init; }
    public bool BudgetEstimated { get; init; } = true;
    /// <summary>Daily use from a connected account (simulated in the prototype).</summary>
    public ImmutableArray<DayUse> Daily { get; init; } = ImmutableArray<DayUse>.Empty;
}

public sealed record MeterItem : Item
{
    public ImmutableArray<Reading> Readings { get; init; } = ImmutableArray<Reading>.Empty;
}

public sealed record SolarItem : Item
{
    public double SystemKw { get; init; } = 6;
    /// <summary>Output you log for a month: (first of month, kWh).</summary>
    public ImmutableArray<Reading> Months { get; init; } = ImmutableArray<Reading>.Empty;
}

/// <summary>The whole persisted state: the home, its items and how much each domain counts.</summary>
public sealed record HearthState
{
    public Home? Home { get; init; }
    public ImmutableArray<Item> Items { get; init; } = ImmutableArray<Item>.Empty;
    public ImmutableDictionary<Domain, Weighting> Counts { get; init; } = ImmutableDictionary<Domain, Weighting>.Empty;
    public int Seq { get; init; }

    public Weighting CountOf(Domain d) => Counts.TryGetValue(d, out var w) ? w : Weighting.Auto;
    public HearthState Replace(Item item) => this with { Items = Items.Select(i => i.Id == item.Id ? item : i).ToImmutableArray() };
}
