using Maison.Controls;
using System.Collections.Immutable;
using Microsoft.UI.Dispatching;
using Uno.Extensions.Navigation;
using Uno.Extensions.Toolkit;

namespace Maison.Presentation;

/// <summary>The health screen. Every number comes from Scoring.Evaluate over the stored state; every action is one Actions.* call saved through the store.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    readonly MaisonStore _store; readonly Clock _clock; readonly INavigator _nav; readonly IThemeService _theme;
    HomeScore _score = null!;
    Domain? _focus;
    // the domain the sheet shows: it keeps the last one after the sheet closes, so the sheet slides away with its
    // content instead of going blank for its exit (_focus is what is open; _shown is what is drawn)
    Domain? _shown;

    public HomeViewModel(MaisonStore store, Clock clock, INavigator navigator, IThemeService theme)
    {
        _store = store; _clock = clock; _nav = navigator; _theme = theme;
        _store.Changed += (_, _) => Refresh();
#if DEBUG
        if (Enum.TryParse<Domain>(Environment.GetEnvironmentVariable("MAISON_FOCUS"), out var f)) _focus = _shown = f;
#endif
        Refresh();
    }

    MaisonState S => _store.State;
    Home H => S.Home ?? new Home();
    DateOnly Today => _clock.Today;

    void Refresh()
    {
        _score = Scoring.Evaluate(S, Today);
        Note = _store.Note ?? "";
        OnPropertyChanged(string.Empty);
    }

    // ---------- header and lede ----------
    public bool IsNight => _theme.IsDark;
    public string DateText => Today.ToString("ddd · MMM d", System.Globalization.CultureInfo.GetCultureInfo("en-CA")).ToUpperInvariant().Replace(".", "");
    string RawHeadline => Scoring.Headline(_score);
    public string Headline => Ui.Glue(RawHeadline);
    public string ScoreText => _score.Score is double s ? Math.Round(s).ToString() : "—";
    // when the item holding Home back is the one the headline above just named, the note only says what it costs; with a
    // sheet open the headline is hidden, so the note names the item again
    public string CapNote => _score.CapNote is null ? "" : _focus == null && _score.Next is { SafetyOverdue: true } n
        && RawHeadline.Contains(Scoring.NounOf(n.Item), StringComparison.OrdinalIgnoreCase) ? $"Held at {Scoring.SafetyCap} until that's done" : _score.CapNote;
    [ObservableProperty] public partial string Note { get; set; } = "";
    [RelayCommand] void DismissNote() { _store.Note = null; Note = ""; }
    public string HomeAria => $"Home health {ScoreText}. " + string.Join(". ", _score.Domains.Where(d => d.Score.HasValue || Shown(d)).Select(d => d.Score is double v ? $"{d.Domain} {Math.Round(v)}" : $"{d.Domain}, nothing yet"));

    // ---------- island ----------
    public HomeParams Look => H.Look;
    public Extras Parts => (H.IsCondo ? Extras.None : Extras.Meter) | (H.Owns ? Extras.Stake : Extras.None) | (H.Type.House ? Extras.Ladder : Extras.None);
    public IReadOnlyList<Beacon> Beacons => _score.Domains.Where(Shown).Select(d => BeaconOf(d.Domain)).ToList();

    /// <summary>The domains this home has: any with items, plus Projects from day one so the first project can be added (U2). Taxes only for owners.</summary>
    bool Shown(DomainScore d) => (d.Items.Count > 0 || d.Domain == Domain.Projects) && (d.Domain != Domain.Taxes || H.Owns);
    public Beacon? FocusBeacon => _focus is Domain f ? BeaconOf(f) : null;

    /// <summary>Each beacon sits on the part it is about ("The house shows it" in the spec), falling back when the home lacks it.</summary>
    Beacon BeaconOf(Domain d)
    {
        string[] marks = d switch
        {
            Domain.Power when S.Items.Any(i => i is SolarItem) => new[] { "solar", "meter", "unit", "door" },
            Domain.Power => new[] { "meter", "unit", "door" },
            Domain.Bills => new[] { "mailbox", "lobby", "door" },
            Domain.Taxes => new[] { "stake", "door" },
            Domain.Care => _score.Of(Domain.Care).Items.Where(i => i.Counted && i.Item.Mark != null).OrderBy(i => i.Score).Select(i => i.Item.Mark!).Append("door").ToArray(),
            _ => new[] { "ladder", "garage", "door" },
        };
        return new Beacon(d, marks, d.ToString());
    }

    // ---------- Home bar ----------
    /// <summary>One segment per measured domain, plus an empty one for a shown domain with nothing to measure yet (a new home's Projects).</summary>
    public IReadOnlyList<SegView> HomeSegs => _score.Domains.Where(d => d.Score.HasValue || Shown(d))
        .Select(d => new SegView(d.Domain.ToString(), d.Domain.ToString().ToUpperInvariant(), d.Share, d.Score ?? 0, _focus == d.Domain, Empty: !d.Score.HasValue,
            Aria: d.Score is double v ? $"{d.Domain}, {Math.Round(v)} of 100" : $"{d.Domain}, nothing measured yet")).ToList();
    public string FocusKey => _focus?.ToString() ?? "";

    // ---------- Next ----------
    public bool HasNext => _score.Next != null && _focus == null;
    public string NextKicker => _score.Next is { } n ? "NEXT · " + n.Item.Domain.ToString().ToUpperInvariant() : "";
    public string NextName => _score.Next?.Item.Name ?? "";
    public string NextStatus => _score.Next?.Status ?? "";
    public string NextAction => _score.Next is { } n ? (n.Action.Length > 0 ? n.Action : "Open") : "";
    public bool ShowQuiet => _score.Next == null && _focus == null;
    public string Hint => _score.Score.HasValue ? "Tap a light on the house to look closer" : "";

    [RelayCommand]
    void DoNext()
    {
        if (_score.Next is { } n) Act(n);
    }

    // ---------- focus and the domain sheet ----------
    public bool IsFocused => _focus != null;
    [RelayCommand]
    void Focus(string? domain)
    {
        _focus = Enum.TryParse<Domain>(domain, out var d) ? d : null; Form = null;
        if (_focus != null) _shown = _focus;
        Refresh();
    }
    [RelayCommand] void Close() { if (Form != null) { Form = null; return; } _focus = null; Refresh(); }

    DomainScore? Sheet => _shown is Domain f ? _score.Of(f) : null;
    public string SheetKicker => _shown switch { Domain.Power => "ELECTRICITY", Domain.Bills => "MONEY OUT", Domain.Taxes => "SET ASIDE", Domain.Care => "UPKEEP", Domain.Projects => "IN PROGRESS", _ => "" };
    public string SheetTitle => _shown?.ToString() ?? "";
    public string SheetScore => Sheet?.Score is double s ? Math.Round(s).ToString() : "";
    public string SheetCapped => Sheet is { Capped: true } ? $"held at {Scoring.MoneyCap}: a bill is overdue" : "";
    public string SheetEmpty => Sheet?.Empty ?? "";
    public string CountsLabel => Sheet is { Score: not null } d ? $"{S.CountOf(d.Domain)} · {Math.Round(d.Share * 100)}%" : "";
    public string Say => Ui.Glue(Sheet?.Items.Where(i => i.Say.Length > 0 && i.Counted).OrderBy(i => i.Score).Select(i => i.Say).FirstOrDefault() ?? (Sheet?.Score >= 85 ? "Nothing here needs you." : ""));
    public IReadOnlyList<SegView> SheetSegs => Sheet?.Items.Where(i => i.Counted).Select(i => new SegView(i.Item.Id, i.Item.Name, i.Share, i.Score!.Value)).ToList() ?? new List<SegView>();

    [RelayCommand]
    void CycleCounts()
    {
        if (_focus is not Domain d) return;
        var next = S.CountOf(d) switch { Weighting.Auto => Weighting.More, Weighting.More => Weighting.Less, _ => Weighting.Auto };
        Save(S with { Counts = S.Counts.SetItem(d, next) });
    }

    public string MetricBig => _shown switch
    {
        Domain.Power => S.Items.OfType<UsageItem>().FirstOrDefault() is { } u && Scoring.MonthlyUse(u, S.Items.OfType<MeterItem>().FirstOrDefault(), H.PowerSource, Today) is double m ? Words.Kwh(m) : "—",
        Domain.Bills => Words.Money(S.Items.OfType<BillItem>().Where(b => b.Domain == Domain.Bills && !b.Autopay && b.Due.DayNumber - Today.DayNumber <= 30 && !(b.PaidOn is DateOnly p && Today.DayNumber - p.DayNumber <= 25)).Sum(b => b.Amount)),
        Domain.Taxes => S.Items.OfType<SetAsideItem>().FirstOrDefault()?.SetAside is decimal a ? Words.Money(a) : "—",
        Domain.Care => Sheet!.Items.Count(i => i.Counted).ToString(),
        Domain.Projects => S.Items.OfType<ProjectItem>().Count(p => !p.Finished).ToString(),
        _ => "",
    };
    public string MetricCaption => _shown switch
    {
        Domain.Power => S.Items.OfType<UsageItem>().FirstOrDefault() is { } u ? (MetricBig == "—" ? (H.PowerSource == PowerSource.Meter ? "a month, once you've logged two readings" : "a month") : $"a month · budget {Words.Kwh(u.BudgetKwh)}") + (H.PowerSource == PowerSource.Connected ? " · simulated Hydro-Québec data" : "") : "",
        Domain.Bills => "due in the next 30 days · " + Sheet!.Items.Count(i => i.Overdue) + " overdue",
        Domain.Taxes => S.Items.OfType<SetAsideItem>().FirstOrDefault() is { } t ? $"set aside of {Words.Money(Scoring.ExpectedAside(t, Today))} expected by now" : "",
        Domain.Care => "tasks counted · " + Sheet!.Items.Count(i => i.Overdue) + " overdue · tap a name to edit it",
        Domain.Projects => S.Items.OfType<ProjectItem>().Any() ? "under way · tap a name to edit it" : "nothing under way yet",
        _ => "",
    };

    public IReadOnlyList<RowView> Rows => Sheet?.Items.OrderBy(i => i.Counted ? i.Score : 101).Select(RowOf).ToList() ?? new List<RowView>();

    RowView RowOf(Scored s)
    {
        // a row says how it counts only when that tells you something: raised stakes, or not counting yet. Its share of
        // the domain (a percentage) is the model's business, not the reader's.
        var counts = !s.Counted ? (s.Item is SlipItem ? "counts from March" : "not counted yet")
            : s.Item is CareItem { Stakes: Stakes.Safety } ? "counts three times" : s.Item is CareItem { Stakes: Stakes.Costly } ? "counts twice" : "";
        double progress = s.Item switch
        {
            CareItem c => CareProgress(c),
            ProjectItem p when p.Steps.Length > 0 => (double)p.Done / p.Steps.Length,
            _ => 0,
        };
        var status = (s.Item.Orphan ? "no longer matches your home · " : "") + s.Status;
        var needs = s.Counted && s.Score < Scoring.NextBelow;
        return new RowView(s.Item.Id, s.Item.Name, status, counts, s.Action, progress, s.Overdue, new RelayCommand(() => Act(s)), new RelayCommand(() => Edit(s.Item)), s.Item.Orphan, needs);
    }
    double CareProgress(CareItem c)
    {
        var (due, interval, inSeason) = Scoring.CareCycle(c, Today);
        return inSeason ? Math.Clamp((Today.DayNumber - (due.DayNumber - interval)) / (double)interval, 0, 1) : 0;
    }

    /// <summary>Every change goes through here. While previewing the coming weeks nothing is saved, so no history is dated in the future.</summary>
    void Save(MaisonState s)
    {
        if (Previewing) { Confirm(ReadOnlyNote, false); return; }
        _store.Save(s);
    }
    const string ReadOnlyNote = "Preview is read-only. Tap Back to today to make changes.";

    /// <summary>The row's main action, which is also the Next card's.</summary>
    void Act(Scored s)
    {
        var id = s.Item.Id; var n = s.Item.Name; var d = s.Item.Domain;
        switch (s.Item)
        {
            case CareItem: Commit(Actions.MarkDone(S, id, Today), $"{n} done", d, celebrate: true); break;
            case BillItem: Commit(Actions.MarkPaid(S, id, Today), $"{n} paid", d, celebrate: true); break;
            case SlipItem: Commit(Actions.Receive(S, id), $"{n} received", d, celebrate: true); break;
            case ProjectItem p when p.Steps.Length > 0:
                var step = p.Steps.FirstOrDefault(x => x.Done == null)?.Text;
                Commit(Actions.TickNext(S, id, Today), step is { Length: > 0 } ? $"{step}: done" : $"{n}: step done", d, celebrate: true); break;
            case SetAsideItem t when t.SetAside is decimal a && Scoring.ExpectedAside(t, Today) - a > 0:
                var add = Scoring.ExpectedAside(t, Today) - a;
                Commit(Actions.AddAside(S, id, add), $"{Words.Money(add)} set aside", d, celebrate: true); break;
            case SetAsideItem t when t.SetAside != null: Commit(Actions.PaidInstalment(S, id, Today), $"{n} instalment paid", d, celebrate: true); break;
            default: Focus(s.Item.Domain.ToString()); Edit(s.Item); break;
        }
    }

    // ---------- the confirmation line, with Undo (S1) ----------
    MaisonState? _undo;
    DispatcherQueueTimer? _toastTimer;
    [ObservableProperty] public partial string Toast { get; set; } = "";
    [ObservableProperty] public partial bool CanUndo { get; set; }

    /// <summary>Save a change, then say what moved, with Undo for five seconds. Undo restores the state from before this change.</summary>
    /// <summary>Something on the list was done (paid, ticked, received): the view answers on the house, at that domain's light.</summary>
    public event Action<Domain>? Completed;

    void Commit(MaisonState next, string what, Domain domain, bool celebrate = false)
    {
        if (Previewing) { Confirm(ReadOnlyNote, false); return; }
        var before = S;
        _store.Save(next); // Changed runs Refresh, so the scores below are the new ones
        var d = _score.Of(domain).Score is double ds ? $" · {domain} {Math.Round(ds)}" : "";
        Confirm($"{what}{d} · Home {ScoreText}", true);
        _undo = before;
        if (celebrate) Completed?.Invoke(domain);
    }

    void Confirm(string text, bool undo)
    {
        Toast = text; CanUndo = undo; _undo = null;
        if (_toastTimer == null)
        {
            _toastTimer = (DispatcherQueue.GetForCurrentThread() ?? App.Ui!).CreateTimer();
            _toastTimer.IsRepeating = false;
            _toastTimer.Tick += (_, _) => { Toast = ""; CanUndo = false; _undo = null; };
        }
        _toastTimer.Stop();
        _toastTimer.Interval = Motion.Span(undo ? 5000 : 3000);
        _toastTimer.Start();
    }

    [RelayCommand]
    void Undo()
    {
        if (_undo is not { } before) return;
        _undo = null;
        _store.Save(before);
        Confirm("Undone.", false);
    }

    // ---------- forms ----------
    [ObservableProperty] public partial FormViewModel? Form { get; set; }
    public bool IsEditing => Form != null;
    partial void OnFormChanged(FormViewModel? value) => OnPropertyChanged(nameof(IsEditing));

    public string AddLabel => _shown switch { Domain.Bills => "Add a bill", Domain.Care => "Add a task", Domain.Projects => "Add a project", _ => "" };
    public string PowerSwitchLabel => _shown == Domain.Power ? (H.PowerSource == PowerSource.Meter ? "Connect Hydro-Québec (simulated)" : "Read the meter instead") : "";

    [RelayCommand]
    void Add()
    {
        switch (_focus)
        {
            case Domain.Bills: Edit(new BillItem { Id = "", Name = "", Domain = Domain.Bills, Amount = 0, Due = Today.AddDays(14) }); break;
            case Domain.Care: Edit(new CareItem { Id = "", Name = "", Domain = Domain.Care, EveryDays = 30, Stakes = Stakes.Costly, Started = Today }); break;
            case Domain.Projects: Edit(new ProjectItem { Id = "", Name = "", Domain = Domain.Projects, Started = Today }); break;
        }
    }

    /// <summary>Connecting is simulated in the prototype: a short wait, then 30 days of made-up daily use.</summary>
    [ObservableProperty] public partial bool Connecting { get; set; }
    [RelayCommand]
    async Task SwitchPower()
    {
        var home = H;
        if (home.PowerSource == PowerSource.Connected)
        {
            var h1 = home with { PowerSource = PowerSource.Meter };
            var (it1, _) = Seed.Apply(h1, S.Items, Today);
            Commit(S with { Home = h1, Items = it1 }, "Back to reading the meter", Domain.Power);
            return;
        }
        Connecting = true;
        await Task.Delay(1400);
        Connecting = false;
        var h2 = home with { PowerSource = PowerSource.Connected };
        var (it2, _) = Seed.Apply(h2, S.Items, Today);
        var next = S with { Home = h2, Items = it2 };
        next = Actions.Do(next, "power.usage", i => i is UsageItem u ? u with { Daily = Simulate.Daily(h2, u.BudgetKwh, Today) } : i);
        Commit(next, "Connected to Hydro-Québec (simulated)", Domain.Power);
    }

    void Edit(Item item)
    {
        var isNew = item.Id.Length == 0;
        void Done() => Form = null;
        FormViewModel f;
        switch (item)
        {
            case BillItem b:
                f = new FormViewModel("bill", isNew ? "New bill" : b.Name, v =>
                {
                    if (!v.TryAmount(out var amt) || amt <= 0) return "Enter the amount, like 120 or 120.50.";
                    var due = v.Due is DateTimeOffset d ? DateOnly.FromDateTime(d.Date) : b.Due;
                    var (id, s0) = IdFor(b, "bills");
                    var nb = b with { Id = id, Name = v.Name.Trim(), Amount = amt, Due = due, Autopay = v.Autopay, EveryMonths = FormViewModel.BillChoices[v.BillEvery].Months, Edited = true, Estimated = false };
                    Commit(Actions.Upsert(s0, nb), $"{nb.Name} {(isNew ? "added" : "saved")}", nb.Domain); Done(); return null;
                }, Done, isNew ? null : () => { Commit(Actions.Remove(S, b.Id), $"{b.Name} deleted", b.Domain); Done(); })
                { Name = b.Name, Amount = b.Amount > 0 ? FormViewModel.Num(b.Amount) : "", Due = new DateTimeOffset(b.Due.ToDateTime(TimeOnly.MinValue)), Autopay = b.Autopay, BillEvery = Array.FindIndex(FormViewModel.BillChoices, c => c.Months == b.EveryMonths) is var bi && bi >= 0 ? bi : 0 };
                if (b.Estimated) f.Note = "Maison estimated this one. Set your own amount and date.";
                break;
            case CareItem c:
                f = new FormViewModel("care", isNew ? "New task" : c.Name, v =>
                {
                    var (id, s0) = IdFor(c, "care");
                    var keepWindows = !c.Windows.IsDefaultOrEmpty && v.Every == EveryIndex(c);
                    var nc = c with
                    {
                        Id = id, Name = v.Name.Trim(), Noun = isNew || v.Name.Trim() != c.Name ? null : c.Noun, Stakes = (Stakes)(v.Stakes + 1), Edited = true,
                        EveryDays = keepWindows ? null : FormViewModel.EveryChoices[v.Every].Days, Windows = keepWindows ? c.Windows : ImmutableArray<MonthDay>.Empty,
                    };
                    Commit(Actions.Upsert(s0, nc), $"{nc.Name} {(isNew ? "added" : "saved")}", nc.Domain); Done(); return null;
                }, Done, isNew ? null : () => { Commit(Actions.Remove(S, c.Id), $"{c.Name} deleted", c.Domain); Done(); })
                { Name = c.Name, Stakes = (int)c.Stakes - 1, Every = EveryIndex(c) };
                if (!c.Windows.IsDefaultOrEmpty) f.Note = "Due by " + string.Join(" and ", c.Windows.Select(w => w.ToString())) + " each year. Picking a different repeat replaces those dates.";
                break;
            case ProjectItem p:
                f = new FormViewModel("project", isNew ? "New project" : p.Name, v =>
                {
                    var (id, s0) = IdFor(p, "projects");
                    var days = v.TargetChoices[v.Target].Days;
                    var target = v.Target == 0 ? null : days < 0 ? p.Target : (DateOnly?)Today.AddDays(days);
                    var np = p with { Id = id, Name = v.Name.Trim(), Size = (ProjectSize)v.Size, Target = target, Edited = true, Steps = v.Steps.Select(x => new Step(x.Id, x.Text.Trim(), x.Done)).Where(x => x.Text.Length > 0).ToImmutableArray() };
                    Commit(Actions.Upsert(s0, np), $"{np.Name} {(isNew ? "added" : "saved")}", np.Domain); Done(); return null;
                }, Done, isNew ? null : () => { Commit(Actions.Remove(S, p.Id), $"{p.Name} deleted", p.Domain); Done(); })
                { Name = p.Name, Size = (int)p.Size };
                if (p.Target is DateOnly tg) { f.TargetChoices.Insert(1, ("By " + Words.Date(tg), -1)); f.Target = 1; }
                f.LoadSteps(p.Steps);
                f.Note = "Progress is steps done out of steps. A project counts more when it's bigger and when it's due within 30 days.";
                break;
            case MeterItem m:
                f = new FormViewModel("reading", "Meter reading", v =>
                {
                    if (!v.TryKwh(out var kwh)) return "Enter the number on the meter, in kWh.";
                    if (!Actions.ReadingOk(S, Today, kwh)) return "That's lower than your last reading. Meters only count up: check the number.";
                    Commit(Actions.LogReading(S, Today, kwh), $"Reading of {FormViewModel.Kwhs(kwh)} kWh saved", Domain.Power); Done(); return null;
                }, Done);
                f.Note = m.Readings.IsDefaultOrEmpty ? "Read the meter today and again in a week: Maison works out your monthly use from the two." : $"Last reading {FormViewModel.Kwhs(m.Readings[^1].Kwh)} kWh, {Words.Ago(Today.DayNumber - m.Readings[^1].On.DayNumber)}.";
                break;
            case UsageItem u:
                f = new FormViewModel("budget", "Monthly budget", v =>
                {
                    if (!v.TryKwh(out var kwh) || kwh <= 0) return "Enter a monthly budget in kWh.";
                    Commit(Actions.Do(S, u.Id, i => ((UsageItem)i) with { BudgetKwh = kwh, BudgetEstimated = false, Edited = true }), "Budget saved", Domain.Power); Done(); return null;
                }, Done)
                { Kwh = FormViewModel.Num(u.BudgetKwh) };
                f.Note = u.BudgetEstimated ? "Maison suggested this from your home and heating. The same month last year on your bill is a better budget." : "";
                break;
            case SolarItem so:
                var month = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1);
                f = new FormViewModel("solar", "Solar output", v =>
                {
                    if (!v.TryKwh(out var kwh)) return "Enter last month's output in kWh, from your inverter app.";
                    Commit(Actions.LogSolar(S, month, kwh), "Solar output saved", Domain.Power); Done(); return null;
                }, Done);
                f.Note = $"Expected for {month:MMMM}: about {FormViewModel.Kwhs(Scoring.ExpectedSolar(so.SystemKw, month.Month))} kWh for a {so.SystemKw:0} kW system.";
                break;
            case SetAsideItem t:
                f = new FormViewModel("aside", "Municipal tax", v =>
                {
                    if (!v.TryAmount(out var amt)) return "Enter how much you have set aside.";
                    Commit(Actions.SetAside(S, t.Id, amt), $"{Words.Money(amt)} set aside so far", t.Domain); Done(); return null;
                }, Done)
                { Amount = t.SetAside is decimal a ? FormViewModel.Num(a) : "" };
                f.Note = $"By now about {Words.Money(Scoring.ExpectedAside(t, Today))} should be aside: {Words.Money(t.Yearly)} a year ÷ 12 × months since the {Words.Date(t.LastInstalment)} instalment.";
                break;
            case SlipItem sl:
                Commit(Actions.Receive(S, sl.Id, !sl.Received), $"{sl.Name} {(sl.Received ? "not received" : "received")}", sl.Domain); return;
            default: return;
        }
        Form = f;
    }
    (string Id, MaisonState State) IdFor(Item item, string prefix)
    {
        if (item.Id.Length > 0) return (item.Id, S);
        var id = Actions.NewId(S, prefix, out var next);
        return (id, next);
    }
    static int EveryIndex(CareItem c)
    {
        var days = c.EveryDays ?? (c.Windows.Length >= 2 ? 182 : 365);
        var best = 0; for (int i = 0; i < FormViewModel.EveryChoices.Length; i++) if (Math.Abs(FormViewModel.EveryChoices[i].Days - days) < Math.Abs(FormViewModel.EveryChoices[best].Days - days)) best = i;
        return best;
    }

    // ---------- settings ----------
    [RelayCommand]
    async Task ToggleTheme()
    {
        await _theme.SetThemeAsync(_theme.IsDark ? AppTheme.Light : AppTheme.Dark);
        OnPropertyChanged(nameof(IsNight));
    }
    [RelayCommand]
    async Task EditHome()
    {
        if (Previewing) { Confirm(ReadOnlyNote, false); return; }
        _focus = null; Form = null; await _nav.NavigateRouteAsync(this, "Onboarding");
    }

    // ---------- look-ahead (Debug builds only) ----------
    /// <summary>Tapping the date previews the coming weeks, in Debug builds only. Release builds never move the clock.</summary>
#if DEBUG
    public bool CanLookAhead => true;
#else
    public bool CanLookAhead => false;
#endif
    public bool Previewing => _clock.OffsetDays != 0;
    public string PreviewText => $"Preview, {_clock.OffsetDays} days ahead. Changes are off.";

    [RelayCommand]
    void LookAhead()
    {
        if (!CanLookAhead) return;
        _clock.OffsetDays = _clock.OffsetDays >= 60 ? 0 : _clock.OffsetDays + 30;
        _focus = null; Form = null;
        Refresh();
    }
    [RelayCommand] void BackToToday() { _clock.OffsetDays = 0; Refresh(); }
}
