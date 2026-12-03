using System.Collections.Immutable;

namespace Hearth.Core.Health;

/// <summary>What you can do to an item, as pure state changes. Each one marks the item as yours (Edited) where it changes your data.</summary>
public static class Actions
{
    public static HearthState Do(HearthState s, string id, Func<Item, Item> f) => s with { Items = s.Items.Select(i => i.Id == id ? f(i) : i).ToImmutableArray() };

    public static HearthState MarkDone(HearthState s, string id, DateOnly today) => Do(s, id, i => i is CareItem c ? c with { Last = today } : i);

    /// <summary>Paying a bill moves its due date to the next cycle.</summary>
    public static HearthState MarkPaid(HearthState s, string id, DateOnly today) => Do(s, id, i => i is BillItem b ? b with { PaidOn = today, Due = NextDue(b, today) } : i);
    static DateOnly NextDue(BillItem b, DateOnly today) { var d = b.Due; do d = d.AddMonths(Math.Max(1, b.EveryMonths)); while (d <= today); return d; }

    public static HearthState LogReading(HearthState s, DateOnly on, double kwh)
        => Do(s, "power.meter", i => i is MeterItem m ? m with { Readings = m.Readings.Where(r => r.On != on).Append(new Reading(on, kwh)).OrderBy(r => r.On).ToImmutableArray() } : i);

    /// <summary>A reading lower than the last one is a mistake (meters only count up).</summary>
    public static bool ReadingOk(HearthState s, DateOnly on, double kwh)
    {
        var m = s.Items.OfType<MeterItem>().FirstOrDefault(); if (m == null) return true;
        var before = m.Readings.Where(r => r.On < on).OrderBy(r => r.On).LastOrDefault();
        return kwh >= 0 && (before == null || kwh >= before.Kwh);
    }

    public static HearthState SetAside(HearthState s, string id, decimal total) => Do(s, id, i => i is SetAsideItem t ? t with { SetAside = Math.Max(0, total), Edited = true, Estimated = false } : i);
    public static HearthState AddAside(HearthState s, string id, decimal amount) => Do(s, id, i => i is SetAsideItem t ? t with { SetAside = (t.SetAside ?? 0) + amount, Edited = true } : i);
    /// <summary>An instalment uses half the year's tax from what was set aside, and the count starts again.</summary>
    public static HearthState PaidInstalment(HearthState s, string id, DateOnly today) => Do(s, id, i => i is SetAsideItem t ? t with { SetAside = Math.Max(0, (t.SetAside ?? 0) - t.Yearly / 2), LastInstalment = today, Edited = true } : i);

    public static HearthState Receive(HearthState s, string id, bool received = true) => Do(s, id, i => i is SlipItem sl ? sl with { Received = received } : i);

    public static HearthState ToggleStep(HearthState s, string projectId, string stepId, DateOnly today) => Do(s, projectId, i => i is ProjectItem p
        ? p with { Steps = p.Steps.Select(st => st.Id == stepId ? st with { Done = st.Done == null ? today : null } : st).ToImmutableArray() } : i);

    /// <summary>The first open step, ticked (the Next card's action for a project).</summary>
    public static HearthState TickNext(HearthState s, string projectId, DateOnly today)
    {
        var p = s.Items.OfType<ProjectItem>().FirstOrDefault(x => x.Id == projectId); var st = p?.Steps.FirstOrDefault(x => x.Done == null);
        return st == null ? s : ToggleStep(s, projectId, st.Id, today);
    }

    public static HearthState LogSolar(HearthState s, DateOnly month, double kwh)
        => Do(s, "power.solar", i => i is SolarItem so ? so with { Months = so.Months.Where(r => r.On != month).Append(new Reading(month, kwh)).OrderBy(r => r.On).ToImmutableArray() } : i);

    public static HearthState Upsert(HearthState s, Item item) => s.Items.Any(i => i.Id == item.Id) ? s.Replace(item) : s with { Items = s.Items.Add(item) };
    public static HearthState Remove(HearthState s, string id) => s with { Items = s.Items.Where(i => i.Id != id).ToImmutableArray() };
    public static string NewId(HearthState s, string prefix, out HearthState next) { next = s with { Seq = s.Seq + 1 }; return $"{prefix}.u{next.Seq}"; }
}

/// <summary>Stand-in data for the prototype's "Connect Hydro-Québec": 30 days of plausible daily use, clearly labelled as simulated in the app.</summary>
public static class Simulate
{
    public static ImmutableArray<DayUse> Daily(Home h, double budgetKwh, DateOnly today, int days = 30, int seed = 7)
    {
        var rnd = new Random(seed); var list = new List<DayUse>();
        for (int i = days; i >= 1; i--)
        {
            var d = today.AddDays(-i);
            var winter = 1 + 0.35 * Math.Cos((d.DayOfYear - 15) / 365.0 * 2 * Math.PI) * (h.Heating is Heating.Baseboard or Heating.ElectricFurnace or Heating.HeatPump ? 1 : 0.3);
            var weekend = d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 1.12 : 1;
            list.Add(new DayUse(d, Math.Round(budgetKwh / 30 * 0.92 * winter * weekend * (0.85 + rnd.NextDouble() * 0.3), 1)));
        }
        return list.ToImmutableArray();
    }
}
