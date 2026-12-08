using System.Collections.ObjectModel;
using System.Globalization;

namespace Maison.Presentation;

/// <summary>Adding or editing one item: a bill, a care task, a project with steps, or a number (reading, budget, set-aside, solar).
/// Weights are never typed in: they come from what you answer (amount, stakes, size and date).</summary>
public sealed partial class FormViewModel : ObservableObject
{
    static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-CA");
    readonly Func<FormViewModel, string?> _save; readonly Action _cancel; readonly Action? _delete;

    public FormViewModel(string kind, string title, Func<FormViewModel, string?> save, Action cancel, Action? delete = null)
    {
        Kind = kind; Title = title; _save = save; _cancel = cancel; _delete = delete;
    }

    public string Kind { get; }
    public string Title { get; }
    public bool CanDelete => _delete != null;
    public bool HasName => Kind is "bill" or "care" or "project";
    public bool HasAmount => Kind is "bill" or "aside" or "yearly";
    public bool HasKwh => Kind is "reading" or "budget" or "solar";
    public bool IsBill => Kind == "bill";
    public bool IsCare => Kind == "care";
    public bool IsProject => Kind == "project";
    public string AmountLabel => Kind switch { "aside" => "SET ASIDE SO FAR", "yearly" => "YEARLY TAX", _ => "AMOUNT" };
    public string KwhLabel => Kind switch { "reading" => "METER READS (KWH)", "budget" => "MONTHLY BUDGET (KWH)", _ => "LAST MONTH'S OUTPUT (KWH)" };

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Amount { get; set; } = "";
    [ObservableProperty] public partial string Kwh { get; set; } = "";
    [ObservableProperty] public partial DateTimeOffset? Due { get; set; }
    [ObservableProperty] public partial bool Autopay { get; set; }
    // each error shows beside the field it is about; a form has at most one number field, amount or kWh
    [ObservableProperty] public partial string NameError { get; set; } = "";
    [ObservableProperty] public partial string ValueError { get; set; } = "";
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial bool DeleteArmed { get; set; }
    [ObservableProperty] public partial string NewStep { get; set; } = "";

    // choices, each a row of chips
    [ObservableProperty] public partial int Every { get; set; } = 2;
    [ObservableProperty] public partial int Stakes { get; set; } = 1;
    [ObservableProperty] public partial int Size { get; set; } = 1;
    [ObservableProperty] public partial int Target { get; set; }
    [ObservableProperty] public partial int BillEvery { get; set; }

    public static readonly (string Label, int Days)[] EveryChoices = { ("1 wk", 7), ("1 mo", 30), ("3 mo", 90), ("6 mo", 182), ("1 yr", 365) };
    public static readonly string[] StakesChoices = { "Minor", "Costly", "Safety" };
    public static readonly string[] SizeChoices = { "Small", "Medium", "Big" };
    public static readonly (string Label, int Months)[] BillChoices = { ("Monthly", 1), ("Every 2 months", 2), ("Yearly", 12) };
    public List<(string Label, int Days)> TargetChoices { get; } = new() { ("No date", 0), ("2 weeks", 14), ("A month", 30), ("3 months", 90) };

    IReadOnlyList<OptionView> Chips(IEnumerable<string> labels, int on, Action<int> set) => labels.Select((l, i) => new OptionView(l, i == on, new RelayCommand(() => set(i)))).ToList();
    public IReadOnlyList<OptionView> EveryOptions => Chips(EveryChoices.Select(c => c.Label), Every, i => Every = i);
    public IReadOnlyList<OptionView> StakesOptions => Chips(StakesChoices, Stakes, i => Stakes = i);
    public IReadOnlyList<OptionView> SizeOptions => Chips(SizeChoices, Size, i => Size = i);
    public IReadOnlyList<OptionView> TargetOptions => Chips(TargetChoices.Select(c => c.Label), Target, i => Target = i);
    public IReadOnlyList<OptionView> BillEveryOptions => Chips(BillChoices.Select(c => c.Label), BillEvery, i => BillEvery = i);
    partial void OnEveryChanged(int value) => OnPropertyChanged(nameof(EveryOptions));
    partial void OnStakesChanged(int value) { OnPropertyChanged(nameof(StakesOptions)); OnPropertyChanged(nameof(StakesNote)); }
    partial void OnSizeChanged(int value) { OnPropertyChanged(nameof(SizeOptions)); OnPropertyChanged(nameof(SizeNote)); }
    partial void OnTargetChanged(int value) => OnPropertyChanged(nameof(TargetOptions));
    partial void OnBillEveryChanged(int value) => OnPropertyChanged(nameof(BillEveryOptions));

    public string StakesNote => Stakes switch { 0 => "Minor if missed: counts once.", 1 => "Costly if missed: counts twice.", _ => "Safety: counts three times, and an overdue one holds Home at 69." };
    public string SizeNote => Size switch { 0 => "Small: about a day, or under $500.", 1 => "Medium: a few weekends, or under $5,000.", _ => "Big: anything more." };

    // project steps
    public ObservableCollection<StepEdit> Steps { get; } = new();
    [RelayCommand]
    void AddStep()
    {
        var t = NewStep.Trim(); if (t.Length == 0) return;
        var st = new StepEdit("s" + Guid.NewGuid().ToString("N")[..6], t, null); st.Remove = new RelayCommand(() => Steps.Remove(st));
        Steps.Add(st); NewStep = "";
    }
    public void LoadSteps(IEnumerable<Step> steps)
    {
        foreach (var s in steps) { var st = new StepEdit(s.Id, s.Text, s.Done); st.Remove = new RelayCommand(() => Steps.Remove(st)); Steps.Add(st); }
    }

    public bool TryAmount(out decimal v) => decimal.TryParse(Amount.Replace("$", "").Replace(",", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out v) && v >= 0;
    public bool TryKwh(out double v) => double.TryParse(Kwh.Replace(",", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0;
    public static string Num(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    public static string Num(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    [RelayCommand]
    void Save()
    {
        NameError = HasName && string.IsNullOrWhiteSpace(Name) ? "Give it a name." : "";
        ValueError = NameError.Length > 0 ? "" : _save(this) ?? "";
    }
    [RelayCommand] void Cancel() => _cancel();
    [RelayCommand]
    void Delete()
    {
        if (!DeleteArmed) { DeleteArmed = true; return; }
        _delete?.Invoke();
    }
    public string DeleteLabel => DeleteArmed ? "Tap again to delete" : "Delete";
    partial void OnDeleteArmedChanged(bool value) => OnPropertyChanged(nameof(DeleteLabel));
    public static string Kwhs(double v) => v.ToString("#,0", En);
}

/// <summary>One project step while editing.</summary>
public sealed partial class StepEdit : ObservableObject
{
    public StepEdit(string id, string text, DateOnly? done) { Id = id; Text = text; Done = done; }
    public string Id { get; }
    [ObservableProperty] public partial string Text { get; set; }
    public DateOnly? Done { get; set; }
    public bool IsDone => Done != null;
    public RelayCommand? Remove { get; set; }
}
