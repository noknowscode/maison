using Maison.Controls;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Uno.Extensions.Navigation;
using Uno.Extensions.Toolkit;

namespace Maison.Presentation;

/// <summary>Build-your-home onboarding: the steps from the canvas prototype plus "Living there", then a reveal of what Maison will watch.
/// Also used to edit the home later (Edit mode starts at the type step and saves straight back).</summary>
public sealed partial class OnboardingViewModel : ObservableObject
{
    static readonly string[] Steps = { "type", "shape", "finish", "yard", "living", "name" };
    static readonly HomeParams SampleRead = new() { Type = "storey2", Roof = "gable", Wall = "brick", WallColor = "clay", RoofColor = "graphite", Garage = "single", Porch = "stoop", Door = "ink", Trees = 1, Hedge = false, Fence = false, Chimney = true, Solar = false };
    static readonly string[] SampleChips = { "Two-storey", "Gable roof", "Brick · clay", "Graphite roof", "Single garage", "Stoop", "Ink door" };
    static readonly string[] Ord = { "Ground", "Second", "Third", "Fourth" };

    readonly MaisonStore _store; readonly Clock _clock; readonly INavigator _nav; readonly DispatcherQueue _ui; readonly IThemeService _theme;
    DispatcherQueueTimer? _tour; int _tourAt;
    string _step;
    HomeParams _look;
    string _name = "Home";
    Tenure _tenure = Tenure.Own; bool _mortgage = true; Heating _heating = Heating.Baseboard; PowerSource _source = PowerSource.Meter;
    bool _fromPhoto; readonly bool _edit;
    readonly Dictionary<HomeParams, HomeParams> _thumbs = new();

    public OnboardingViewModel(MaisonStore store, Clock clock, INavigator navigator, IThemeService theme)
    {
        _store = store; _clock = clock; _nav = navigator; _theme = theme; _ui = App.Ui ?? DispatcherQueue.GetForCurrentThread();
        if (store.State.Home is Home h)
        {
            // editing: start from the home as it is
            _edit = true; _step = "type"; _look = h.Look; _name = h.Name; _tenure = h.Tenure; _mortgage = h.Mortgage; _heating = h.Heating; _source = h.PowerSource;
        }
        else
        {
            _step = "welcome"; _look = DefaultLook;
            _tour = _ui.CreateTimer(); _tour.Interval = Motion.Span(2800); _tour.Tick += (_, _) => Tour(); _tour.Start();
        }
        Name = _name;
#if DEBUG
        if (Environment.GetEnvironmentVariable("MAISON_STEP") is { Length: > 0 } st) { _step = st; _tour?.Stop(); if (Environment.GetEnvironmentVariable("MAISON_TYPE") is { Length: > 0 } ty) _look = HomeOptions.Normalize(_look with { Type = ty, Pool = true }); }
#endif
    }

    /// <summary>The welcome screen walks through home types until you start.</summary>
    void Tour()
    {
        if (_step != "welcome") { _tour?.Stop(); return; }
        var tour = new[] { "bungalow", "plex", "cottage", "tower", "townhouse", "storey2", "lowrise" };
        _tourAt = (_tourAt + 1) % tour.Length;
        _look = HomeOptions.Random(_look with { Type = tour[_tourAt], Floor = 3, Floors = 12 });
        OnPropertyChanged(nameof(Look));
    }

    // ---------- bindable state ----------
    public string Step => _step;
    public HomeParams Look => _look;
    public bool IsWelcome => _step == "welcome";
    public bool IsPhoto => _step == "photo";
    public bool IsScan => _step == "scan";
    public bool IsReveal => _step == "reveal";
    public bool IsBuilding => Array.IndexOf(Steps, _step) >= 0;
    public bool IsType => _step == "type";
    public bool IsName => _step == "name";
    public bool ShowHouse => _step is not ("photo" or "scan");
    public bool ShowPin => (IsBuilding || IsReveal) && !HomeOptions.TypeOf(_look.Type).House;
    public bool ShowSurprise => IsBuilding && _step is "type" or "shape" or "finish" or "yard";
    public bool FromPhoto => _fromPhoto && IsBuilding && Array.IndexOf(Steps, _step) < 3;
    public string Kicker => IsBuilding ? $"Step {Array.IndexOf(Steps, _step) + 1} of {Steps.Length}" : "";
    public string NextLabel => _step == "name" ? (_edit ? "Save" : "Finish") : "Next";
    public int StepIndex => Array.IndexOf(Steps, _step);
    public IReadOnlyList<string> PhotoChips => SampleChips;
    public bool IsEdit => _edit;
    public bool IsNight => _theme.IsDark;
    public bool ShowBackButton => !IsWelcome && !IsReveal;

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial ImageSource? Photo { get; set; }
    public bool HasPhoto => Photo != null;
    partial void OnPhotoChanged(ImageSource? value) => OnPropertyChanged(nameof(HasPhoto));

    [RelayCommand]
    async Task PickPhoto()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            foreach (var ext in new[] { ".jpg", ".jpeg", ".png", ".heic" }) picker.FileTypeFilter.Add(ext);
            var f = await picker.PickSingleFileAsync();
            if (f == null) return;
            using var stream = await f.OpenReadAsync();
            var bmp = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            await bmp.SetSourceAsync(stream);
            Photo = bmp;
        }
        catch (Exception) { PhotoError = "That photo couldn't be opened. Try another, or build it by hand."; }
    }
    [ObservableProperty] public partial string PhotoError { get; set; } = "";

    public string Title => _step switch
    {
        "type" => "What kind of home?",
        "shape" => HomeOptions.TypeOf(_look.Type) switch { { House: true } => "Its shape.", { Key: "townhouse" } => "Which one is yours?", { Key: "plex" } => "Which floor is yours?", { Key: "lowrise" } => "Where are you in the building?", _ => "How high up are you?" },
        "finish" => HomeOptions.TypeOf(_look.Type).Condo ? "What does it look like?" : "What is it made of?",
        "yard" => HomeOptions.TypeOf(_look.Type).Condo ? "A few small things." : "Around the house.",
        "living" => "Living there.",
        "name" => "What do you call it?",
        _ => "",
    };

    // a short name stays on one line ("Chez nous", never "Chez / nous")
    public string RevealTitle => "Welcome home" + (Name is { Length: > 0 } n && n != "Home" ? ", " + (n.Length <= 20 ? n.Replace(' ', '\u00A0') : n) : "") + ".";

    // ---------- step controls ----------
    void Set(HomeParams q) { _look = HomeOptions.Normalize(q); Refresh(); }

    OptionView Opt(string label, bool on, Action pick, string? icon = null) => new(label, on, new RelayCommand(pick), Icon: icon);

    public IReadOnlyList<TileView> Tiles => !IsType ? Array.Empty<TileView>() : HomeOptions.Types.Select(t =>
    {
        var tp = _look with { Type = t.Key, Trees = 1, Floors = 12, Floor = 4 };
        return new TileView(t.Key, t.Label, t.Blurb, HomeOptions.Normalize(tp), _look.Type == t.Key, new RelayCommand(() => Set(_look with { Type = t.Key, Floor = t.Key == "tower" ? Math.Max(_look.Floor, 7) : _look.Floor })));
    }).ToList();

    static readonly Dictionary<string, string> RoofIcons = new() { ["gable"] = "M3 13 12 5l9 8M6 11v8h12v-8", ["hip"] = "M3 13l5-6h8l5 6M6 13v6h12v-6", ["flat"] = "M4 8h16M6 8v11h12V8" };
    static readonly Dictionary<string, string> WallIcons = new() { ["siding"] = "M5 5h14v14H5zM5 9.7h14M5 14.3h14", ["brick"] = "M5 5h14v14H5zM5 9.7h14M5 14.3h14M10 5v4.7M15 9.7v4.6M10 14.3v4.7", ["boards"] = "M5 5h14v14H5zM9.7 5v14M14.3 5v14", ["smooth"] = "M5 5h14v14H5z" };

    public IReadOnlyList<GroupView> Groups
    {
        get
        {
            var p = _look; var t = HomeOptions.TypeOf(p.Type); var g = new List<GroupView>();
            GroupView Seg(string label, IEnumerable<OptionView> o, int cols = 3) => new(label, "seg", o.ToList(), cols);
            GroupView Sw(string label, IReadOnlyList<(string Key, string Label)> map, string current, string prefix, Func<string, HomeParams> set)
                => new(label, "swatch", map.Select(m => new OptionView(m.Label, current == m.Key, new RelayCommand(() => Set(set(m.Key))), Ui.FromSk(Palette.Swatch(prefix, m.Key)))).ToList(), 4);
            var roofs = t.Roofs.Select(r => Opt(char.ToUpperInvariant(r[0]) + r[1..], p.Roof == r, () => Set(p with { Roof = r }), RoofIcons[r]));
            switch (_step)
            {
                case "shape" when t.House:
                    g.Add(Seg("Roof", roofs));
                    g.Add(Seg("Garage", new[] { ("none", "None"), ("single", "Single"), ("double", "Double") }.Select(x => Opt(x.Item2, p.Garage == x.Item1, () => Set(p with { Garage = x.Item1 })))));
                    g.Add(Seg("Front door", new[] { ("none", "Just a door"), ("stoop", "Stoop"), ("porch", "Porch") }.Select(x => Opt(x.Item2, p.Porch == x.Item1, () => Set(p with { Porch = x.Item1 })))));
                    break;
                case "shape" when t.Key == "townhouse":
                    g.Add(Seg("Your unit", new[] { "Left", "Middle", "Right" }.Select((l, i) => Opt(l, p.Unit == i, () => Set(p with { Unit = i })))));
                    g.Add(Seg("Roof", roofs));
                    break;
                case "shape" when t.Key == "plex":
                    g.Add(Seg("Your floor", new[] { 1, 2, 3 }.Select(f => Opt(Ord[f - 1], p.Floor == f, () => Set(p with { Floor = f })))));
                    break;
                case "shape" when t.Key == "lowrise":
                    g.Add(Seg("Your floor", new[] { 1, 2, 3, 4 }.Select(f => Opt(f == 4 ? "Penthouse" : Ord[f - 1], p.Floor == f, () => Set(p with { Floor = f }))), 2));
                    g.Add(Seg("Side", new[] { "left", "right" }.Select(s => Opt(s == "left" ? "Left" : "Right", p.Side == s, () => Set(p with { Side = s }))), 2));
                    break;
                case "shape":
                    g.Add(new GroupView("Floors in the building", "stepper", Array.Empty<OptionView>(), 1, p.Floors.ToString(), new RelayCommand(() => Set(p with { Floors = Math.Max(6, p.Floors - 1) })), new RelayCommand(() => Set(p with { Floors = Math.Min(24, p.Floors + 1) }))));
                    g.Add(new GroupView("Your floor", "stepper", Array.Empty<OptionView>(), 1, p.Floor.ToString(), new RelayCommand(() => Set(p with { Floor = Math.Max(1, p.Floor - 1) })), new RelayCommand(() => Set(p with { Floor = Math.Min(p.Floors, p.Floor + 1) }))));
                    break;
                case "finish":
                    g.Add(Seg("Walls", HomeOptions.Textures.Select(w => Opt(w.Label, p.Wall == w.Key, () => Set(p with { Wall = w.Key }), WallIcons[w.Key])), 2));
                    g.Add(Sw(p.Wall == "brick" ? "Brick colour" : "Wall colour", HomeOptions.Walls, p.WallColor, p.Wall == "brick" ? "b" : "w", k => p with { WallColor = k }));
                    g.Add(Sw(p.Roof == "flat" ? "Roof deck" : "Roof", HomeOptions.Roofs, p.RoofColor, "r", k => p with { RoofColor = k }));
                    if (!t.Condo) g.Add(Sw("Door", HomeOptions.Doors, p.Door, "d", k => p with { Door = k }));
                    break;
                case "yard":
                    g.Add(Seg("Trees", new[] { 0, 1, 2, 3 }.Select(n => Opt(n == 0 ? "None" : n.ToString(), p.Trees == n, () => Set(p with { Trees = n }))), 4));
                    OptionView Tog(string label, bool on, Func<HomeParams> flip) => Opt(label, on, () => Set(flip()));
                    if (t.House) g.Add(Seg("Extras", new[]
                    {
                        Tog("Hedge", p.Hedge, () => p with { Hedge = !p.Hedge }), Tog("Fence", p.Fence, () => p with { Fence = !p.Fence }),
                        Tog("Chimney", p.Chimney, () => p with { Chimney = !p.Chimney }), Tog("Solar", p.Solar, () => p with { Solar = !p.Solar }),
                        Opt("Pool", p.Pool, () => { var on = !p.Pool; Set(p with { Pool = on }); if (on) PoolShown?.Invoke(this, EventArgs.Empty); }),
                    }));
                    else if (t.Condo) g.Add(Seg("Extras", new[] { Tog("Balcony plants", p.Planters, () => p with { Planters = !p.Planters }), Tog("Solar on the roof", p.Solar, () => p with { Solar = !p.Solar }) }, 2));
                    else g.Add(Seg("Extras", new[] { Tog("Hedge", p.Hedge, () => p with { Hedge = !p.Hedge }), Tog("Fence", p.Fence, () => p with { Fence = !p.Fence }), Tog("Solar", p.Solar, () => p with { Solar = !p.Solar }) }));
                    break;
                case "living":
                    g.Add(Seg("Do you own it or rent it?", new[] { Opt("Own", _tenure == Tenure.Own, () => { _tenure = Tenure.Own; Refresh(); }), Opt("Rent", _tenure == Tenure.Rent, () => { _tenure = Tenure.Rent; Refresh(); }) }, 2));
                    if (_tenure == Tenure.Own) g.Add(Seg("A mortgage on it?", new[] { Opt("Yes", _mortgage, () => { _mortgage = true; Refresh(); }), Opt("No", !_mortgage, () => { _mortgage = false; Refresh(); }) }, 2));
                    g.Add(Seg("How is it heated?", new[] { (Heating.Baseboard, "Baseboards"), (Heating.HeatPump, "Heat pump"), (Heating.ElectricFurnace, "Electric furnace"), (Heating.Gas, "Gas"), (Heating.Oil, "Oil"), (Heating.Wood, "Wood stove") }
                        .Select(x => Opt(x.Item2, _heating == x.Item1, () => { _heating = x.Item1; Refresh(); })), 2));
                    g.Add(Seg("How should Maison see your power use?", new[]
                    {
                        Opt("I'll read the meter", _source == PowerSource.Meter, () => { _source = PowerSource.Meter; Refresh(); }),
                        Opt("Connect Hydro-Québec", _source == PowerSource.Connected, () => { _source = PowerSource.Connected; Refresh(); }),
                    }, 1));
                    break;
                case "name":
                    var names = t.House ? new[] { "Home", "The house", "Chez nous", "Our place" } : t.Condo ? new[] { "Home", "The condo", "Our place", "Le nid" } : new[] { "Home", "The flat", "Our place", "Chez nous" };
                    g.Add(Seg("Or pick one", names.Select(n => Opt(n, Name == n, () => Name = n)), 2));
                    break;
            }
            return g;
        }
    }

    public string LivingNote => _step == "living" && _source == PowerSource.Connected ? "In this prototype the connection is simulated: Maison makes up 30 days of use so you can see how it works." : "";

    /// <summary>Raised when the pool is switched on, so the page can swing the island round to the back yard.</summary>
    public event EventHandler? PoolShown;

    void Refresh() => OnPropertyChanged(string.Empty);
    partial void OnNameChanged(string value) { OnPropertyChanged(nameof(RevealTitle)); OnPropertyChanged(nameof(Groups)); }

    // ---------- moving between steps ----------
    void Go(string step) { _step = step; Refresh(); }

    /// <summary>Building starts from a plain default home, whatever the welcome tour was showing.</summary>
    [RelayCommand] void Start() { _tour?.Stop(); _look = DefaultLook; Go("type"); }
    static readonly HomeParams DefaultLook = HomeOptions.Normalize(new HomeParams { Type = "storey2", Roof = "gable", Porch = "stoop", Trees = 2, Hedge = true, Chimney = true });
    [RelayCommand] void ToPhoto() => Go("photo");

    [RelayCommand]
    void Next()
    {
        var i = Array.IndexOf(Steps, _step);
        if (i >= 0 && i < Steps.Length - 1) Go(Steps[i + 1]);
        else if (_step == "name") Finish();
    }

    [RelayCommand]
    async Task Back()
    {
        var i = Array.IndexOf(Steps, _step);
        if (_step == "photo") Go("welcome");
        else if (_step == "scan") Go("photo");
        else if (i > 0) Go(Steps[i - 1]);
        else if (_edit) await _nav.NavigateBackAsync(this);
        else Go("welcome");
    }

    [RelayCommand]
    void Surprise()
    {
        var q = _look;
        if (_step == "type") q = q with { Type = HomeOptions.Types[Random.Shared.Next(HomeOptions.Types.Count)].Key };
        Set(HomeOptions.Random(q));
    }

    /// <summary>Stand-in for reading a photo: no vision model in the prototype, so it proposes a sample home you then edit.</summary>
    [RelayCommand]
    async Task ReadPhoto()
    {
        Go("scan");
        await Task.Delay(3400);
        if (_step != "scan") return;
        _fromPhoto = true; _look = HomeOptions.Normalize(SampleRead); Go("type");
    }

    public Home Draft => new() { Look = _look, Name = string.IsNullOrWhiteSpace(Name) ? "Home" : Name.Trim(), Tenure = _tenure, Mortgage = _tenure == Tenure.Own && _mortgage, Heating = _heating, PowerSource = _source, Since = _store.State.Home?.Since ?? _clock.Today };

    public IReadOnlyList<RevealGroup> Reveal { get; private set; } = Array.Empty<RevealGroup>();
    public string RevealCount { get; private set; } = "";

    async void Finish()
    {
        var today = _clock.Today; var home = Draft;
        var (items, change) = Seed.Apply(home, _store.State.Items, today);
        var state = _store.State with { Home = home, Items = items };
        // a connected account starts with 30 days of (simulated) use
        if (home.PowerSource == PowerSource.Connected)
            state = Actions.Do(state, "power.usage", i => i is UsageItem u && u.Daily.IsDefaultOrEmpty ? u with { Daily = Simulate.Daily(home, u.BudgetKwh, today) } : i);
        if (_edit)
        {
            var parts = new List<string>();
            if (change.Added.Count > 0) parts.Add("Added " + string.Join(", ", change.Added.Select(a => a.Name.ToLowerInvariant())));
            if (change.Removed.Count > 0) parts.Add("removed " + string.Join(", ", change.Removed.Select(a => a.Name.ToLowerInvariant())));
            if (change.Kept.Count > 0) parts.Add("kept " + string.Join(", ", change.Kept.Select(a => a.Name.ToLowerInvariant())) + " (no longer matches your home)");
            // the note is set before saving, so the home screen picks it up when it refreshes
            _store.Note = parts.Count > 0 ? Words.Cap(string.Join("; ", parts)) + "." : "Saved. Nothing to add or remove.";
            _store.Save(state);
            await _nav.NavigateBackAsync(this);
            return;
        }
        _store.Save(state);
        Reveal = state.Items.GroupBy(i => i.Domain).OrderBy(gr => Array.IndexOf(Scoring.Order, gr.Key)).Select(gr => new RevealGroup(gr.Key.ToString(),
            gr.Select(i => new RevealLine(i.Part ?? "", i.Name, RevealDetail(i))).ToList())).ToList();
        RevealCount = $"Maison made {state.Items.Length} things to watch";
        Go("reveal");
    }

    static string RevealDetail(Item i) => i switch
    {
        CareItem { EveryDays: int d } => d switch { 7 => "every week", 30 => "every month", 42 => "every six weeks", 90 => "every 3 months", 182 => "twice a year", 365 => "every year", 730 => "every two years", _ => $"every {d} days" } + (i is CareItem { SeasonFrom: int f, SeasonTo: int t } ? $", {Month(f)} to {Month(t)}" : ""),
        CareItem c => "by " + string.Join(" and ", c.Windows.Select(w => w.ToString())),
        BillItem b => Words.Money(b.Amount) + (b.EveryMonths == 12 ? " a year" : " a month") + (b.Estimated ? ", estimate" : ""),
        SetAsideItem t => Words.Money(t.Yearly) + " a year, estimate",
        SlipItem => "from March 1",
        UsageItem u => "budget " + Words.Kwh(u.BudgetKwh) + " a month",
        MeterItem => "a reading every few weeks",
        SolarItem => "output each month",
        _ => "",
    };
    static string Month(int m) => new DateOnly(2001, m, 1).ToString("MMM", System.Globalization.CultureInfo.InvariantCulture);

    [RelayCommand]
    async Task Open() => await _nav.NavigateRouteAsync(this, "Home", qualifier: Qualifiers.ClearBackStack);
}
