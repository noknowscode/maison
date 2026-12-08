using System.Collections.Immutable;
using Maison.Core.Health;
using Maison.Core.Iso;
using Xunit;

namespace Maison.Core.Tests;

/// <summary>One test per rule in the health model spec ("The five domains" and "Rolling up").</summary>
public class HealthRuleTests
{
    static readonly DateOnly Today = new(2026, 12, 2);

    [Theory]
    [InlineData(0.5, 100)] [InlineData(0.75, 100)] [InlineData(1.0, 75)] [InlineData(1.1, 60)] [InlineData(1.5, 10)] [InlineData(3, 10)]
    public void Care_cycle_score(double f, double expected) => Assert.Equal(expected, Scoring.CycleScore(f), 3);

    [Theory]
    [InlineData(0.8, 100)] [InlineData(0.9, 100)] [InlineData(1.0, 85)] [InlineData(1.1, 70)] [InlineData(1.2, 50)] [InlineData(2, 20)]
    public void Power_usage_against_budget(double ratio, double expected) => Assert.Equal(expected, Scoring.UsageScore(ratio), 3);

    [Theory]
    [InlineData(1.0, 100)] [InlineData(0.9, 100)] [InlineData(0.7, 70)] [InlineData(0.5, 40)] [InlineData(0.2, 40)]
    public void Solar_output_against_expected(double ratio, double expected) => Assert.Equal(expected, Scoring.SolarScore(ratio), 3);

    [Theory]
    [InlineData(30, 95)] [InlineData(7, 80)] [InlineData(2, 60)] [InlineData(-1, 25)]
    public void Bill_score_by_days_to_due(int days, double expected)
    {
        var b = new BillItem { Id = "b", Name = "B", Amount = 100, Due = Today.AddDays(days) };
        Assert.Equal(expected, Scoring.BillScore(b, Today, out _, out var overdue));
        Assert.Equal(days < 0, overdue);
    }

    [Fact]
    public void Bill_paid_or_autopay_is_100()
    {
        Assert.Equal(100, Scoring.BillScore(new BillItem { Id = "b", Name = "B", Amount = 50, Due = Today.AddDays(1), Autopay = true }, Today, out _, out _));
        Assert.Equal(100, Scoring.BillScore(new BillItem { Id = "b", Name = "B", Amount = 50, Due = Today.AddDays(28), PaidOn = Today.AddDays(-2) }, Today, out _, out _));
    }

    [Theory]
    [InlineData(75, 1.81)] [InlineData(215, 2.66)] [InlineData(1840, 5.28)]
    public void Bill_weight_grows_slowly_with_amount(double amount, double expected) => Assert.Equal(expected, Scoring.BillWeight((decimal)amount), 2);

    [Fact]
    public void Municipal_set_aside_expected_and_score()
    {
        var t = new SetAsideItem { Id = "t", Name = "Municipal tax", Yearly = 4200, LastInstalment = new DateOnly(2026, 6, 1), SetAside = 1000 };
        var exp = Scoring.ExpectedAside(t, Today); // about six months since June 1
        Assert.InRange(exp, 2100, 2150);
        Assert.Equal(100, Scoring.AsideScore(2200, exp));
        Assert.Equal(20, Scoring.AsideScore(0, exp));
        Assert.Equal(100 - 2 * 10, Scoring.AsideScore(exp * 0.9m, exp), 1);
    }

    [Fact]
    public void Unknown_set_aside_is_not_scored()
    {
        var s = State(new SetAsideItem { Id = "taxes.municipal", Name = "Municipal tax", Domain = Domain.Taxes, Yearly = 4200, LastInstalment = new DateOnly(2026, 6, 1) });
        Assert.Null(Scoring.Evaluate(s, Today).Of(Domain.Taxes).Score);
    }

    [Fact]
    public void Slips_count_only_from_March_1_to_April_30()
    {
        Assert.False(Scoring.SlipSeason(new DateOnly(2026, 12, 2)));
        Assert.False(Scoring.SlipSeason(new DateOnly(2027, 2, 28)));
        Assert.True(Scoring.SlipSeason(new DateOnly(2027, 3, 1)));
        var s = State(new SlipItem { Id = "taxes.slip.t4", Name = "T4 slip", Domain = Domain.Taxes });
        Assert.Null(Scoring.Evaluate(s, Today).Of(Domain.Taxes).Score);
        Assert.Equal(75, Scoring.Evaluate(s, new DateOnly(2027, 3, 10)).Of(Domain.Taxes).Score);
    }

    [Fact]
    public void Usage_from_two_readings_projects_a_month()
    {
        var m = new MeterItem { Id = "power.meter", Name = "Meter", Domain = Domain.Power, Readings = ImmutableArray.Create(new Reading(Today.AddDays(-10), 1000), new Reading(Today, 1400)) };
        var u = new UsageItem { Id = "power.usage", Name = "Use", Domain = Domain.Power, BudgetKwh = 1200 };
        Assert.Equal(1200, Scoring.MonthlyUse(u, m, PowerSource.Meter, Today)!.Value, 3);
        Assert.Null(Scoring.MonthlyUse(u, m with { Readings = ImmutableArray.Create(new Reading(Today, 1400)) }, PowerSource.Meter, Today));
    }

    [Theory]
    [InlineData(3, 100)] [InlineData(10, 80)] [InlineData(20, 60)]
    public void Meter_reading_freshness(int daysAgo, double expected)
    {
        var s = State(new MeterItem { Id = "power.meter", Name = "Meter", Domain = Domain.Power, Readings = ImmutableArray.Create(new Reading(Today.AddDays(-daysAgo), 100)) });
        Assert.Equal(expected, Scoring.Evaluate(s, Today).Of(Domain.Power).Score);
    }

    [Fact]
    public void Project_is_the_lower_of_momentum_and_schedule()
    {
        Assert.Equal(100, Scoring.Momentum(7)); Assert.Equal(60, Scoring.Momentum(30), 3); Assert.Equal(50, Scoring.Momentum(31));
        Assert.Equal(100, Scoring.Schedule(40, 50, false));
        Assert.Equal(100 - 1.2 * 20, Scoring.Schedule(20, 50, false), 3);
        Assert.Equal(35, Scoring.Schedule(80, 120, true));
        var p = new ProjectItem
        {
            Id = "p", Name = "Repaint the hallway", Domain = Domain.Projects, Size = ProjectSize.Medium, Started = Today.AddDays(-40), Target = Today.AddDays(22),
            Steps = ImmutableArray.Create(new Step("a", "Buy paint", Today.AddDays(-30)), new Step("b", "Patch walls"), new Step("c", "Prime"), new Step("d", "Paint")),
        };
        var sc = Scoring.ScoreItem(p, State(p), Today);
        // momentum: last step 30 days ago -> 60; schedule: 25% done vs 64.5% elapsed -> 100 - 1.2 * 29.5
        Assert.Equal(Math.Min(60, 100 - 1.2 * (100.0 * 40 / 62 - 25 - 10)), sc.Score!.Value, 3);
        Assert.Equal(3, sc.Weight); // medium x 1.5 when due within 30 days
    }

    [Fact]
    public void Care_windows_count_from_the_window_a_task_satisfies()
    {
        var gutters = new CareItem { Id = "g", Name = "Gutters", Windows = ImmutableArray.Create(new MonthDay(5, 31), new MonthDay(11, 15)), Started = new DateOnly(2026, 1, 10) };
        // done in October counts for Nov 15, so May 31 is next
        var (due, interval, _) = Scoring.CareCycle(gutters with { Last = new DateOnly(2026, 10, 3) }, Today);
        Assert.Equal(new DateOnly(2027, 5, 31), due); Assert.Equal(197, interval);
        // never done since Maison started counting in January: May 31 was due and is long past
        Assert.Equal(new DateOnly(2026, 5, 31), Scoring.CareCycle(gutters, Today).Due);
    }

    [Fact]
    public void Seasonal_task_is_not_scored_out_of_season()
    {
        var pool = new CareItem { Id = "care.pool.test", Name = "Pool water test", Domain = Domain.Care, EveryDays = 7, SeasonFrom = 5, SeasonTo = 9, Started = new DateOnly(2026, 4, 1), Stakes = Stakes.Costly };
        Assert.Null(Scoring.Evaluate(State(pool), Today).Of(Domain.Care).Score);
        // in season, the clock starts on May 1 at the latest
        Assert.Equal(75, Scoring.Evaluate(State(pool), new DateOnly(2026, 5, 8)).Of(Domain.Care).Score);
    }

    [Fact]
    public void Home_is_the_weighted_mean_with_domain_settings()
    {
        var s = State(
            new BillItem { Id = "b", Name = "B", Domain = Domain.Bills, Amount = 100, Due = Today.AddDays(30) },          // 95
            new CareItem { Id = "c", Name = "C", Domain = Domain.Care, EveryDays = 10, Started = Today.AddDays(-10) });   // 75
        Assert.Equal(85, Scoring.Evaluate(s, Today).Score);
        var more = s with { Counts = ImmutableDictionary<Domain, Weighting>.Empty.Add(Domain.Care, Weighting.More) };
        Assert.Equal(Math.Round((95 + 2 * 75) / 3.0, 1), Scoring.Evaluate(more, Today).Score);
        var less = s with { Counts = ImmutableDictionary<Domain, Weighting>.Empty.Add(Domain.Care, Weighting.Less) };
        Assert.Equal(Math.Round((95 + 0.5 * 75) / 1.5, 1), Scoring.Evaluate(less, Today).Score);
    }

    [Theory]
    [InlineData("Furnace filter", "the furnace filter")]
    [InlineData("HVAC service", "HVAC service")]
    [InlineData("Clean the gutters", "\u201CClean the gutters\u201D")]
    [InlineData("Test the smoke alarms on every floor", "\u201CTest the smoke alarms on every floor\u201D")]
    public void A_name_you_wrote_reads_as_a_noun(string name, string noun) =>
        Assert.Equal(noun, Scoring.NounOf(new CareItem { Id = "c", Name = name, Domain = Domain.Care }));

    [Fact]
    public void A_reason_too_long_for_the_headline_leaves_it_to_the_next_card()
    {
        var s = State(new CareItem { Id = "care.long", Name = "Test the smoke and carbon monoxide alarms on every floor", Domain = Domain.Care,
            Stakes = Stakes.Safety, EveryDays = 100, Started = Today.AddDays(-102) });
        var h = Scoring.Evaluate(s, Today);
        Assert.True(h.Next!.Say.Length > Scoring.SayFits);
        Assert.Equal(h.Band + ".", Scoring.Headline(h));
    }

    [Fact]
    public void Overdue_safety_task_holds_Home_at_69()
    {
        var s = State(
            new BillItem { Id = "b", Name = "B", Domain = Domain.Bills, Amount = 100, Due = Today.AddDays(30), Autopay = true },
            new CareItem { Id = "care.alarms", Name = "Smoke alarms", Domain = Domain.Care, Stakes = Stakes.Safety, EveryDays = 100, Started = Today.AddDays(-102) });
        var h = Scoring.Evaluate(s, Today);
        Assert.Equal(69, h.Score); Assert.NotNull(h.CapNote); Assert.Equal("care.alarms", h.Next!.Item.Id);
    }

    [Fact]
    public void Overdue_bill_holds_Bills_at_59()
    {
        var s = State(
            new BillItem { Id = "a", Name = "A", Domain = Domain.Bills, Amount = 20, Due = Today.AddDays(-1) },
            new BillItem { Id = "b", Name = "B", Domain = Domain.Bills, Amount = 5000, Due = Today.AddDays(1), Autopay = true });
        var d = Scoring.Evaluate(s, Today).Of(Domain.Bills);
        Assert.Equal(59, d.Score); Assert.True(d.Capped);
    }

    [Theory]
    [InlineData(90, "All quiet")] [InlineData(85, "All quiet")] [InlineData(84.9, "Mostly well")] [InlineData(70, "Mostly well")] [InlineData(55, "A few things need you")] [InlineData(49, "Needs attention")]
    public void Bands(double score, string band) => Assert.Equal(band, Scoring.BandOf(score));

    [Fact]
    public void Next_is_the_item_that_adds_most_and_shares_add_up()
    {
        var s = State(
            new BillItem { Id = "small", Name = "Small", Domain = Domain.Bills, Amount = 10, Due = Today.AddDays(5) },
            new BillItem { Id = "big", Name = "Big", Domain = Domain.Bills, Amount = 2000, Due = Today.AddDays(5) },
            new CareItem { Id = "c", Name = "C", Domain = Domain.Care, EveryDays = 100, Started = Today.AddDays(-10) });
        var h = Scoring.Evaluate(s, Today);
        Assert.Equal("big", h.Next!.Item.Id);
        Assert.Equal(1.0, h.Domains.SelectMany(d => d.Items).Sum(i => i.Share), 6);
    }

    [Fact]
    public void Nothing_is_next_when_nothing_needs_you()
    {
        var s = State(new BillItem { Id = "school", Name = "School tax", Domain = Domain.Taxes, Amount = 380, Due = Today.AddDays(300) });
        var h = Scoring.Evaluate(s, Today);
        Assert.Null(h.Next);
        Assert.EndsWith("Nothing needs you today.", Scoring.Headline(h));
    }

    static MaisonState State(params Item[] items) => new() { Home = new Home { Since = Today }, Items = items.ToImmutableArray() };
}

/// <summary>The six test homes from the spec: each gets the right items, and nothing for parts it lacks.</summary>
public class SeedTests
{
    static readonly DateOnly Today = new(2026, 12, 2);
    static HashSet<string> Ids(Home h) => Seed.Templates(h, Today).Select(i => i.Id).ToHashSet();

    [Fact]
    public void House_with_pool_gets_pool_care()
    {
        var ids = Ids(new Home { Look = new HomeParams { Type = "bungalow", Pool = true, Chimney = true, Garage = "single" } });
        Assert.Contains("care.pool.test", ids); Assert.Contains("care.pool.open", ids); Assert.Contains("care.chimney", ids); Assert.Contains("care.garage", ids); Assert.Contains("care.gutters", ids);
    }

    [Fact]
    public void Condo_has_fees_and_no_exterior_care()
    {
        var ids = Ids(new Home { Look = new HomeParams { Type = "lowrise", Pool = true, Hedge = true, Trees = 2 } });
        Assert.Contains("bills.condofees", ids);
        Assert.DoesNotContain(ids, i => i is "care.gutters" or "care.roof" or "care.drains" or "care.hedge" or "care.trees" or "care.tap" or "care.walls" || i.StartsWith("care.pool"));
        Assert.Contains("care.alarms", ids);
    }

    [Fact]
    public void Renter_has_rent_and_no_taxes_or_exterior_care()
    {
        var ids = Ids(new Home { Look = new HomeParams { Type = "storey2", Chimney = true }, Tenure = Tenure.Rent });
        Assert.Contains("bills.rent", ids); Assert.Contains("bills.contents", ids);
        Assert.DoesNotContain(ids, i => i.StartsWith("taxes.") || i is "bills.mortgage" or "care.chimney" or "care.gutters" or "care.tap");
        var s = new MaisonState { Home = new Home { Tenure = Tenure.Rent, Since = Today }, Items = Seed.Templates(new Home { Tenure = Tenure.Rent }, Today).ToImmutableArray() };
        Assert.Equal("Taxes don't apply when you rent.", Scoring.Evaluate(s, Today).Of(Domain.Taxes).Empty);
    }

    [Fact]
    public void Plex_owner_checks_stairs_and_flat_roof()
    {
        var ids = Ids(new Home { Look = new HomeParams { Type = "plex" } });
        Assert.Contains("care.stairs", ids); Assert.Contains("care.drains", ids); Assert.DoesNotContain("care.gutters", ids);
    }

    [Fact]
    public void No_chimney_no_sweep_and_heating_follows_the_answer()
    {
        Assert.DoesNotContain("care.chimney", Ids(new Home { Look = new HomeParams { Chimney = false } }));
        Assert.DoesNotContain(Ids(new Home { Heating = Heating.Baseboard }), i => i.StartsWith("care.heat"));
        Assert.Contains("care.heat.filter", Ids(new Home { Heating = Heating.HeatPump }));
        Assert.Contains("care.heat.service", Ids(new Home { Heating = Heating.Gas }));
    }

    [Fact]
    public void Solar_home_measures_output()
    {
        var ids = Ids(new Home { Look = new HomeParams { Solar = true } });
        Assert.Contains("power.solar", ids); Assert.Contains("care.solar", ids);
    }

    [Fact]
    public void Day_one_is_calm_and_asks_for_a_meter_reading()
    {
        var h = new Home { Look = new HomeParams { Type = "storey2", Chimney = true, Pool = true }, Since = Today };
        var s = new MaisonState { Home = h, Items = Seed.Templates(h, Today).ToImmutableArray() };
        var score = Scoring.Evaluate(s, Today);
        Assert.True(score.Score >= 85, $"day one {score.Score}");
        Assert.Equal("power.meter", score.Next!.Item.Id);
        Assert.Null(score.CapNote);
    }

    [Fact]
    public void Reseed_keeps_history_flags_touched_and_drops_untouched()
    {
        var h = new Home { Look = new HomeParams { Type = "storey2", Chimney = true, Pool = true, Hedge = false }, Since = Today };
        var (items, _) = Seed.Apply(h, ImmutableArray<Item>.Empty, Today);
        var s = new MaisonState { Home = h, Items = items };
        s = Actions.MarkDone(s, "care.chimney", Today);
        var later = Today.AddDays(20);
        var (items2, change) = Seed.Apply(h with { Look = h.Look with { Chimney = false, Pool = false, Hedge = true } }, s.Items, later);
        Assert.Contains(items2, i => i.Id == "care.chimney" && i.Orphan);           // touched: kept, flagged
        Assert.DoesNotContain(items2, i => i.Id == "care.pool.test");                 // untouched: removed
        Assert.Contains(change.Added, i => i.Id == "care.hedge");                     // new part: added
        Assert.Equal(Today, items2.OfType<CareItem>().First(i => i.Id == "care.alarms").Started); // clock kept
    }
}
