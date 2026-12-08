using Maison.Controls;
using Windows.UI.Core;

namespace Maison.Presentation;

public sealed partial class HomePage : Page
{
    public HomeViewModel? ViewModel { get; private set; }

    public HomePage()
    {
        InitializeComponent();
        // xaml-lint: allow codebehind - typed view model for x:Bind, and Android back closing the sheet (platform glue)
        DataContextChanged += (_, _) =>
        {
            if (ViewModel != null) { ViewModel.PropertyChanged -= OnVm; ViewModel.Completed -= OnDone; }
            ViewModel = DataContext as HomeViewModel;
            if (ViewModel != null) { ViewModel.PropertyChanged += OnVm; ViewModel.Completed += OnDone; }
            Bindings.Update();
        };
        Unloaded += (_, _) => Listen(false);
        Loaded += (_, _) => { Motion.Enter(Root, 0, 8); Sync(); };
    }

    bool _listening;
    // xaml-lint: allow codebehind - view-only motion: the sheet, bar, toast and next card are choreographed from VM changes
    void OnVm(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { Listen(ViewModel?.IsFocused == true); Sync(); }

    // the confirmation floats at the foot of the page: while it shows, the next card steps up out of its way and the
    // hint under it fades, so nothing it covers is lost; they come back when it goes
    double _room;
    void MakeRoom(bool toast)
    {
        // the hint fades once per toast; the card's lift is re-measured on every change, because the card it lifts
        // can change under the toast (a completion brings the next item in)
        if (toast != _roomy) { _roomy = toast; Motion.FadeTo(HintText, toast ? 0 : 1); }
        Lift(toast ? Room() : 0);
        // a change that also shows the card (a sheet closing) is measured before the card is laid out, which over-lifts
        // it by about 30 pt: measure once more after the next layout pass
        if (toast && !_settling)
        {
            _settling = true;
            void Again(object? s, object e) { NextBlock.LayoutUpdated -= Again; _settling = false; if (_roomy) Lift(Room()); }
            NextBlock.LayoutUpdated += Again;
        }
    }
    bool _settling;
    void Lift(double need)
    {
        if (Math.Abs(need - _room) < 0.5) return;
        _room = need; Motion.Shift(NextBlock, 0, -need);
    }

    double Room()
    {
        double need = 0;
        try
        {
            // measured from the foot of the page (the Next block is the last row), so a layout change above can't skew it
            ToastBox.Measure(new Windows.Foundation.Size(Math.Max(0, Root.ActualWidth - 40), double.PositiveInfinity));
            var toastRise = 16 + Math.Max(52, ToastBox.DesiredSize.Height) + 8;
            // xaml-lint: allow codebehind - reads visibility to measure the room the toast needs; sets nothing
            var card = NextCard.Visibility == Visibility.Visible ? NextCard : null;
            var cardBottom = card == null ? 0 : card.TransformToVisual(NextBlock).TransformPoint(new Windows.Foundation.Point(0, card.ActualHeight)).Y
                - (card.RenderTransform is Microsoft.UI.Xaml.Media.CompositeTransform ct ? ct.TranslateY : 0);
            var clear = NextBlock.ActualHeight - cardBottom;   // room under the card already
            need = card == null ? 0 : Math.Max(0, toastRise - clear);
        }
        catch (Exception) { }
        return need;
    }

    // something done: the house answers at that domain's light; the score counts and the bar grows on their own
    void OnDone(Domain d) => Island.Pulse(d);

    // ---------- motion (view-only): the sheet slides, the bar glides, the Undo line rises, the next item steps in ----------
    bool _sheetOpen, _checked, _roomy; string _toast = ""; string? _next, _headline;
    void Sync()
    {
        if (ViewModel is not { } vm) return;
        if (vm.IsFocused != _sheetOpen)
        {
            _sheetOpen = vm.IsFocused;
            // xaml-lint: allow overlay - the sheet shares the page with the bar and the zoomed island (one continuous scene), and it must stay visible through its exit; IsFocused drives it
            if (_sheetOpen) { Motion.Flip(BarBlock, Root); Sheet.Visibility = Visibility.Visible; Motion.Enter(Sheet, 0, 72); }
            else
            {
                Motion.Exit(Sheet, 0, 56, Motion.Normal, () => ViewModel?.IsFocused == true);
                Motion.Flip(BarBlock, Root); Motion.Enter(Lede, 0, -6);
                if (vm.HasNext) Motion.Enter(NextCard, 0, 12);
            }
        }
        // a headline or held-back note that changes length moves the bar: let it glide there, and the new words fade up
        var h = vm.Headline + "\n" + vm.CapNote;
        if (h != _headline)
        {
            var had = _headline; _headline = h;
            if (had != null && !vm.IsFocused) { Motion.Flip(BarBlock, Root); Motion.Enter(Lede, 0, 0, Motion.Fast); }
        }
        var t = vm.Toast ?? "";
        if (t != _toast)
        {
            var was = _toast; _toast = t; _checked = false;
            if (t.Length > 0)
            {
                ToastText.Text = t;
                // xaml-lint: allow codebehind - the toast stays visible through its exit animation, so motion owns its visibility
                if (was.Length == 0) { ToastBox.Visibility = Visibility.Visible; Motion.Enter(ToastBox, 0, 18, Motion.Normal); }
            }
            else Motion.Exit(ToastBox, 0, 12, Motion.Fast, () => (ViewModel?.Toast ?? "").Length > 0);
        }
        // each confirmation springs its check, a new one included, so a second tick is acknowledged too (CanUndo
        // arrives just after the text, so this runs on every change)
        var undo = t.Length > 0 && vm.CanUndo;
        if (undo && !_checked) { _checked = true; Motion.Pop(ToastCheck, 0.4, 520); }
        MakeRoom(t.Length > 0 && !vm.IsFocused);
        var n = vm.HasNext ? vm.NextName : "";
        if (n != _next)
        {
            var had = _next; _next = n;
            if (had is { Length: > 0 } && n.Length > 0 && !vm.IsFocused) Motion.Enter(NextCard, 0, 12);
        }
    }

    // back closes the form, then the sheet; subscribed only while one is open (Android 16 consumes back for any live subscriber)
    void Listen(bool on)
    {
        if (on == _listening) return;
        _listening = on;
        var nav = SystemNavigationManager.GetForCurrentView();
        if (on) nav.BackRequested += OnBack; else nav.BackRequested -= OnBack;
    }
    // xaml-lint: allow codebehind - the system back gesture closes the sheet; there is no XAML hook for BackRequested
    void OnBack(object? sender, BackRequestedEventArgs e)
    {
        if (ViewModel?.IsFocused != true) return;
        e.Handled = true;
        ViewModel.CloseCommand.Execute(null);
    }
}
