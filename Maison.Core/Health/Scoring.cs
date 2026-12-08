namespace Maison.Core.Health;

/// <summary>An item with its score (null when Maison can't measure it yet), weight inside its domain, and what to say about it.</summary>
public sealed record Scored(Item Item, double? Score, double Weight, string Status, bool Overdue, bool SafetyOverdue, string Action, string Say)
{
    public bool Counted => Score.HasValue && Weight > 0;
    /// <summary>This item's share of the Home number (0..1), filled in by the roll-up.</summary>
    public double Share { get; init; }
}

public sealed record DomainScore(Domain Domain, double? Score, double Multiplier, IReadOnlyList<Scored> Items, double Share, bool Capped, string? Empty);

public sealed record HomeScore(double? Score, string Band, IReadOnlyList<DomainScore> Domains, string? CapNote, Scored? Next, double NextGain)
{
    public DomainScore Of(Domain d) => Domains.First(x => x.Domain == d);
}

/// <summary>Every rule from the health model spec, as pure functions of the state and today's date.</summary>
public static class Scoring
{
    public const int SafetyCap = 69, MoneyCap = 59;
    /// <summary>The longest reason that still fits the headline's three lines after its band (Newsreader at 26 pt on a 372 pt column).</summary>
    public const int SayFits = 68;
    /// <summary>Only an item scoring under this can be Next: due within a week, overdue or behind. A bill due in ten months never is.</summary>
    public const int NextBelow = 90;
    public static readonly Domain[] Order = { Domain.Power, Domain.Bills, Domain.Taxes, Domain.Care, Domain.Projects };

    public static double MultiplierOf(Weighting w) => w switch { Weighting.Less => 0.5, Weighting.More => 2, _ => 1 };

    public static string BandOf(double score) => score >= 85 ? "All quiet" : score >= 70 ? "Mostly well" : score >= 50 ? "A few things need you" : "Needs attention";

    // ---------- care ----------
    /// <summary>When a care task falls due, and the length of its cycle.</summary>
    public static (DateOnly Due, int Interval, bool InSeason) CareCycle(CareItem c, DateOnly today)
    {
        var from = c.Last ?? c.Started;
        var inSeason = true;
        if (c.SeasonFrom is int sf && c.SeasonTo is int st)
        {
            inSeason = today.Month >= sf && today.Month <= st;
            // out of season the clock rests; in season it starts again at the season's first day
            var seasonStart = new DateOnly(today.Year, sf, 1);
            if (inSeason && from < seasonStart) from = seasonStart;
        }
        if (c.EveryDays is int every) return (from.AddDays(every), every, inSeason);
        var ws = c.Windows.IsDefaultOrEmpty ? new[] { new MonthDay(12, 31) } : c.Windows.ToArray();
        var dates = Enumerable.Range(from.Year - 1, 4).SelectMany(y => ws.Select(w => w.In(y))).OrderBy(d => d).ToList();
        // done: it counts for the first window on or after the day it was done, and the next window is due.
        // not done yet: the first window after Maison started counting is due.
        var due = c.Last is DateOnly last ? dates.First(d => d > dates.First(x => x >= last)) : dates.First(d => d > from);
        var prev = dates.LastOrDefault(d => d < due);
        var interval = prev == default ? 365 : due.DayNumber - prev.DayNumber;
        return (due, interval, inSeason);
    }

    /// <summary>100 up to 75% of the cycle, 75 at the due date, then 15 points per extra 10% of the cycle, floor 10.</summary>
    public static double CycleScore(double f) => f <= 0.75 ? 100 : f <= 1 ? 100 - (f - 0.75) / 0.25 * 25 : Math.Max(10, 75 - (f - 1) / 0.1 * 15);

    static Scored ScoreCare(CareItem c, DateOnly today)
    {
        var (due, interval, inSeason) = CareCycle(c, today);
        var w = (double)(int)c.Stakes;
        var days = due.DayNumber - today.DayNumber;
        if (!inSeason) return new Scored(c, null, w, "out of season until " + Words.Date(new DateOnly(today.Year + (today.Month > c.SeasonTo ? 1 : 0), c.SeasonFrom!.Value, 1)), false, false, "Done", "");
        var f = (today.DayNumber - (due.DayNumber - interval)) / (double)interval;
        var s = CycleScore(f); var overdue = days < 0;
        var status = (c.Windows.IsDefaultOrEmpty ? Words.Due(days) : (days < 0 ? Words.Due(days) : "by " + Words.Date(due) + " · " + Words.Span(days)))
                     + (c.Last is DateOnly l ? " · done " + Words.Ago(today.DayNumber - l.DayNumber) : "");
        var say = overdue ? $"{Words.Cap(NounOf(c))} is {Words.Span(-days)} overdue." : days <= 7 ? $"{Words.Cap(NounOf(c))} is {Words.Due(days)}." : "";
        return new Scored(c, s, w, status, overdue, overdue && c.Stakes == Stakes.Safety, "Done", say);
    }

    // ---------- bills ----------
    public static double BillScore(BillItem b, DateOnly today, out string status, out bool overdue)
    {
        var days = b.Due.DayNumber - today.DayNumber; overdue = false;
        if (b.Autopay) { status = $"{Words.Money(b.Amount)} · autopay {Words.Date(b.Due)}"; return 100; }
        if (b.PaidOn is DateOnly paid && today.DayNumber - paid.DayNumber <= 25 && days > 7) { status = $"paid {Words.Ago(today.DayNumber - paid.DayNumber)} · next {Words.Date(b.Due)}"; return 100; }
        status = $"{Words.Money(b.Amount)} · {Words.Due(days)}";
        if (days < 0) { overdue = true; return 25; }
        return days <= 2 ? 60 : days <= 7 ? 80 : 95;
    }
    /// <summary>Weight grows with the amount, slowly: 1 + log2(1 + amount / $100).</summary>
    public static double BillWeight(decimal amount) => 1 + Math.Log2(1 + (double)amount / 100);

    static Scored ScoreBill(BillItem b, DateOnly today)
    {
        var s = BillScore(b, today, out var status, out var overdue);
        var w = b.Domain == Domain.Taxes ? 1 : BillWeight(b.Amount);
        var days = b.Due.DayNumber - today.DayNumber;
        var say = overdue ? $"{Words.Cap(NounOf(b))} is {Words.Span(-days)} overdue." : s <= 80 ? $"{Words.Cap(NounOf(b))} is {Words.Due(days)}." : "";
        return new Scored(b, s, w, (b.Estimated ? "estimate · " : "") + status, overdue, false, b.Autopay ? "" : "Paid", say);
    }

    // ---------- taxes ----------
    public static decimal ExpectedAside(SetAsideItem t, DateOnly today)
    {
        var months = Math.Max(0, (today.DayNumber - t.LastInstalment.DayNumber) / 30.44);
        return Math.Round(t.Yearly / 12m * (decimal)months, 0);
    }
    /// <summary>100 when what's aside meets what should be, minus 2 points per percentage point behind, floor 20.</summary>
    public static double AsideScore(decimal aside, decimal expected)
    {
        if (expected <= 0 || aside >= expected) return 100;
        var behind = (double)((expected - aside) / expected * 100);
        return Math.Max(20, 100 - 2 * behind);
    }
    static Scored ScoreAside(SetAsideItem t, DateOnly today)
    {
        var exp = ExpectedAside(t, today);
        if (t.SetAside is not decimal aside) return new Scored(t, null, 3, $"How much is set aside? About {Words.Money(exp)} by now", false, false, "Set amount", "");
        var s = AsideScore(aside, exp);
        var gap = Math.Max(0, exp - aside);
        return new Scored(t, s, 3, $"{Words.Money(aside)} of {Words.Money(exp)} by now", false, false, gap > 0 ? "Set aside " + Words.Money(gap) : "Paid instalment",
            gap > 0 && s < 85 ? $"The tax set-aside is {Words.Money(gap)} behind." : "");
    }
    /// <summary>Slips count from March 1, once employers have issued them, until the April 30 filing deadline.</summary>
    public static bool SlipSeason(DateOnly today) => today.Month is 3 or 4;
    static Scored ScoreSlip(SlipItem sl, DateOnly today)
    {
        if (!SlipSeason(today)) return new Scored(sl, null, 0.5, sl.Received ? "received" : "counted from March 1", false, false, "Got it", "");
        return new Scored(sl, sl.Received ? 100 : 75, 0.5, sl.Received ? "received" : "not in yet", false, false, sl.Received ? "" : "Got it", "");
    }

    // ---------- power ----------
    /// <summary>Use against budget: 100 at or under 90%, 70 at 110%, then 20 points per extra 10%, floor 20.</summary>
    public static double UsageScore(double ratio) => ratio <= 0.9 ? 100 : ratio <= 1.1 ? 100 - (ratio - 0.9) / 0.2 * 30 : Math.Max(20, 70 - (ratio - 1.1) / 0.1 * 20);

    /// <summary>Use over the last 30 days: summed from a connected account, or computed from the last two readings.</summary>
    public static double? MonthlyUse(UsageItem u, MeterItem? m, PowerSource source, DateOnly today)
    {
        if (source == PowerSource.Connected)
        {
            var recent = u.Daily.Where(d => d.On > today.AddDays(-30) && d.On <= today).ToList();
            return recent.Count >= 7 ? recent.Sum(d => d.Kwh) / recent.Count * 30 : null;
        }
        if (m == null || m.Readings.Length < 2) return null;
        var rs = m.Readings.OrderBy(r => r.On).ToList(); var a = rs[^2]; var b = rs[^1];
        var days = b.On.DayNumber - a.On.DayNumber;
        if (days < 3 || b.Kwh < a.Kwh) return null;
        return (b.Kwh - a.Kwh) / days * 30;
    }
    static Scored ScoreUsage(UsageItem u, MeterItem? m, PowerSource source, DateOnly today)
    {
        var use = MonthlyUse(u, m, source, today);
        if (use is not double month) return new Scored(u, null, 3, source == PowerSource.Meter ? "needs two readings a few days apart" : "connecting…", false, false, source == PowerSource.Meter ? "Log reading" : "", "");
        var ratio = month / u.BudgetKwh; var s = UsageScore(ratio);
        var pct = (int)Math.Round(ratio * 100);
        return new Scored(u, s, 3, $"{Words.Kwh(month)} a month · {pct}% of budget", false, false, "",
            ratio > 1.1 ? $"Power use is running {pct - 100}% over budget." : "");
    }
    static Scored ScoreMeter(MeterItem m, DateOnly today)
    {
        if (m.Readings.IsDefaultOrEmpty) return new Scored(m, 60, 1, "no reading yet", false, false, "Log reading", "Log your first meter reading to start measuring power.");
        var last = m.Readings.Max(r => r.On); var days = today.DayNumber - last.DayNumber;
        var s = days <= 7 ? 100 : days <= 14 ? 80 : 60;
        return new Scored(m, s, 1, "last read " + Words.Ago(days), false, false, "Log reading", days > 14 ? "The meter hasn't been read in " + Words.Span(days) + "." : "");
    }
    /// <summary>Expected output of a 1 kW system in southern Québec, kWh per month.</summary>
    static readonly double[] SolarPerKw = { 47, 67, 100, 117, 133, 137, 138, 125, 100, 70, 43, 37 };
    public static double ExpectedSolar(double systemKw, int month) => SolarPerKw[month - 1] * systemKw;
    /// <summary>100 at 90% or more of expected, falling evenly to 40 at 50%.</summary>
    public static double SolarScore(double ratio) => ratio >= 0.9 ? 100 : ratio <= 0.5 ? 40 : 40 + (ratio - 0.5) / 0.4 * 60;
    static Scored ScoreSolar(SolarItem so, DateOnly today)
    {
        var lastMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var rec = so.Months.Where(r => r.On >= lastMonth.AddMonths(-1)).OrderByDescending(r => r.On).FirstOrDefault();
        if (rec == null) return new Scored(so, null, 2, $"log {Words.Date(lastMonth)[..3]}'s output to compare", false, false, "Log output", "");
        var exp = ExpectedSolar(so.SystemKw, rec.On.Month); var ratio = rec.Kwh / exp;
        return new Scored(so, SolarScore(ratio), 2, $"{Words.Kwh(rec.Kwh)} in {rec.On:MMM} · {(int)Math.Round(ratio * 100)}% of expected", false, false, "Log output",
            ratio < 0.7 ? "The solar panels made less than expected last month." : "");
    }

    // ---------- projects ----------
    /// <summary>100 if a step was ticked in the last 7 days, falling to 60 at 30 days, then 50.</summary>
    public static double Momentum(int daysSinceStep) => daysSinceStep <= 7 ? 100 : daysSinceStep <= 30 ? 100 - (daysSinceStep - 7) / 23.0 * 40 : 50;
    /// <summary>100 while progress is within 10 points of time elapsed, minus 1.2 per point behind, 35 once past the target.</summary>
    public static double Schedule(double progressPct, double elapsedPct, bool pastTarget)
    {
        if (pastTarget && progressPct < 100) return 35;
        var behind = elapsedPct - progressPct;
        return behind <= 10 ? 100 : Math.Max(35, 100 - 1.2 * (behind - 10));
    }
    public static double ProjectWeight(ProjectItem p, DateOnly today)
    {
        var w = p.Size switch { ProjectSize.Small => 1.0, ProjectSize.Big => 3.0, _ => 2.0 };
        return p.Target is DateOnly t && t.DayNumber - today.DayNumber <= 30 ? w * 1.5 : w;
    }
    static Scored ScoreProject(ProjectItem p, DateOnly today)
    {
        var w = ProjectWeight(p, today);
        if (p.Finished) return new Scored(p, null, w, "finished", false, false, "", "");
        var lastStep = p.Steps.Where(s => s.Done != null).Select(s => s.Done!.Value).DefaultIfEmpty(p.Started).Max();
        var mom = Momentum(today.DayNumber - lastStep.DayNumber);
        var progress = p.Steps.Length == 0 ? 0 : 100.0 * p.Done / p.Steps.Length;
        double sched = 100;
        if (p.Target is DateOnly t)
        {
            var span = Math.Max(1, t.DayNumber - p.Started.DayNumber);
            sched = Schedule(progress, 100.0 * (today.DayNumber - p.Started.DayNumber) / span, today > t);
        }
        var s = Math.Min(mom, sched);
        var status = (p.Steps.Length == 0 ? "no steps yet" : $"{p.Done} of {p.Steps.Length} step{(p.Steps.Length == 1 ? "" : "s")}") + (p.Target is DateOnly tt ? (today > tt ? " · past target" : " · due " + Words.Date(tt)) : "");
        var say = sched < 85 && p.Target is DateOnly t2 ? $"{Words.Cap(NounOf(p))} is behind for {Words.Date(t2)}." : mom < 85 ? $"{Words.Cap(NounOf(p))} hasn't moved in {Words.Span(today.DayNumber - lastStep.DayNumber)}." : "";
        return new Scored(p, s, w, status, false, false, p.Steps.Length == 0 ? "Add step" : "Tick step", say);
    }

    /// <summary>The item as a sentence names it: its Noun, else "the" plus its name in lower case.</summary>
    /// <summary>The item as a noun inside a sentence. Seeded items carry their own (Noun). A name you wrote yourself reads
    /// as "the furnace filter" when it is a thing, and stays as written, in quotes, when it is a task ("Clean the gutters"),
    /// because "the clean the gutters" is not a sentence. Projects keep their name.</summary>
    public static string NounOf(Item i)
    {
        if (i.Noun is { } noun) return noun;
        if (i is ProjectItem) return i.Name;
        var first = i.Name.Split(' ', 2)[0].ToLowerInvariant();
        if (TaskVerbs.Contains(first)) return "\u201C" + i.Name + "\u201D";
        return i.Name.Length > 1 && char.IsUpper(i.Name[0]) && !char.IsUpper(i.Name[1]) ? "the " + char.ToLowerInvariant(i.Name[0]) + i.Name[1..] : i.Name;
    }

    static readonly HashSet<string> TaskVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "aerate", "book", "buy", "call", "caulk", "change", "check", "clean", "clear", "close", "cover", "cut", "descale", "drain",
        "dust", "empty", "fix", "flush", "inspect", "install", "mow", "oil", "open", "order", "paint", "pay", "plant", "polish",
        "prune", "rake", "recaulk", "refill", "renew", "repaint", "repair", "replace", "reseal", "salt", "schedule", "seal",
        "service", "shovel", "spray", "stain", "store", "sweep", "swap", "test", "tighten", "treat", "trim", "uncover", "update",
        "vacuum", "wash", "water", "winterize",
    };

    public static Scored ScoreItem(Item item, MaisonState state, DateOnly today) => item switch
    {
        CareItem c => ScoreCare(c, today),
        BillItem b => ScoreBill(b, today),
        SetAsideItem t => ScoreAside(t, today),
        SlipItem sl => ScoreSlip(sl, today),
        UsageItem u => ScoreUsage(u, state.Items.OfType<MeterItem>().FirstOrDefault(), state.Home?.PowerSource ?? PowerSource.Meter, today),
        MeterItem m => ScoreMeter(m, today),
        SolarItem so => ScoreSolar(so, today),
        ProjectItem p => ScoreProject(p, today),
        _ => new Scored(item, null, 0, "", false, false, "", ""),
    };

    static string? EmptyReason(Domain d, MaisonState s) => d switch
    {
        Domain.Taxes when s.Home is { Owns: false } => "Taxes don't apply when you rent.",
        Domain.Projects => "Add a project to track it here.",
        _ => "Nothing to measure yet.",
    };

    /// <summary>Score every item, roll up to domains and Home, apply the caps and pick the Next item.</summary>
    public static HomeScore Evaluate(MaisonState state, DateOnly today, bool pickNext = true)
    {
        var scored = state.Items.Select(i => ScoreItem(i, state, today)).ToList();
        return Roll(state, scored, today, pickNext);
    }

    static HomeScore Roll(MaisonState state, List<Scored> scored, DateOnly today, bool pickNext)
    {
        var domains = new List<(Domain D, double? S, double M, List<Scored> Items, bool Capped)>();
        foreach (var d in Order)
        {
            var items = scored.Where(x => x.Item.Domain == d).ToList();
            var counted = items.Where(x => x.Counted).ToList();
            double? s = null; var capped = false;
            if (counted.Count > 0)
            {
                s = counted.Sum(x => x.Weight * x.Score!.Value) / counted.Sum(x => x.Weight);
                // an overdue bill holds Bills at 59 or below
                if (d == Domain.Bills && counted.Any(x => x.Overdue) && s > MoneyCap) { s = MoneyCap; capped = true; }
            }
            domains.Add((d, s, MultiplierOf(state.CountOf(d)), items, capped));
        }
        var live = domains.Where(x => x.S.HasValue).ToList();
        var sumW = live.Sum(x => x.M);
        double? home = live.Count == 0 ? null : live.Sum(x => x.M * x.S!.Value) / sumW;
        string? capNote = null;
        var safety = scored.FirstOrDefault(x => x.SafetyOverdue);
        if (home > SafetyCap && safety != null) { home = SafetyCap; capNote = $"Held at {SafetyCap}: {NounOf(safety.Item)} is overdue"; }

        var result = domains.Select(x =>
        {
            var share = x.S.HasValue && sumW > 0 ? x.M / sumW : 0;
            var countedW = x.Items.Where(i => i.Counted).Sum(i => i.Weight);
            var items = x.Items.Select(i => i with { Share = i.Counted && countedW > 0 ? i.Weight / countedW * share : 0 }).ToList();
            return new DomainScore(x.D, x.S.HasValue ? Math.Round(x.S.Value, 1) : null, x.M, items, share, x.Capped, x.Items.Count == 0 || !x.S.HasValue ? EmptyReason(x.D, state) : null);
        }).ToList();

        Scored? next = null; double gain = 0;
        if (pickNext && home.HasValue)
        {
            // the item whose fix adds the most Home points, found by fixing each one and rolling up again
            foreach (var cand in result.SelectMany(d => d.Items).Where(i => i.Counted && i.Score < NextBelow))
            {
                var fixedList = scored.Select(x => x.Item.Id == cand.Item.Id ? x with { Score = 100, Overdue = false, SafetyOverdue = false } : x).ToList();
                var after = Roll(state, fixedList, today, false).Score ?? 0;
                var g = after - home.Value;
                if (g > gain + 1e-9 || (Math.Abs(g - gain) < 1e-9 && next != null && cand.Weight > next.Weight)) { gain = g; next = cand; }
            }
            if (gain < 0.5) next = null;
        }
        return new HomeScore(home.HasValue ? Math.Round(home.Value, 1) : null, home.HasValue ? BandOf(home.Value) : "Getting to know your home", result, capNote, next, Math.Round(gain, 1));
    }

    /// <summary>The sentence under HOME HEALTH: the band, then the reason that matters most.</summary>
    public static string Headline(HomeScore h)
    {
        var band = h.Band + ".";
        // a reason too long for three lines would be cut before its verdict; the Next card carries the item then
        if (h.Next is { Say.Length: > 0 } n) return n.Say.Length <= SayFits ? band + " " + n.Say : band;
        if (h.Next != null) return band + " " + Words.Cap(NounOf(h.Next.Item)) + " is next.";
        return h.Score.HasValue ? band + " Nothing needs you today." : band;
    }
}
