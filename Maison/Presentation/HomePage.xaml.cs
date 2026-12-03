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
            if (ViewModel != null) ViewModel.PropertyChanged -= OnVm;
            ViewModel = DataContext as HomeViewModel;
            if (ViewModel != null) ViewModel.PropertyChanged += OnVm;
            Bindings.Update();
        };
        Unloaded += (_, _) => Listen(false);
        Lede.SizeChanged += (_, e) => { if (e.NewSize.Height > 0) _ledeH = (float)e.NewSize.Height + 6; };
        Loaded += (_, _) => { Motion.Enter(Root, 0, 8); Sync(); };
    }

    bool _listening;
    void OnVm(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { Listen(ViewModel?.IsFocused == true); Sync(); }

    // ---------- motion (view-only): the sheet slides, the bar glides, the Undo line rises, the next item steps in ----------
    bool _sheetOpen; string _toast = ""; string? _next; float _ledeH = 110;
    void Sync()
    {
        if (ViewModel is not { } vm) return;
        if (vm.IsFocused != _sheetOpen)
        {
            _sheetOpen = vm.IsFocused;
            if (_sheetOpen) { Sheet.Visibility = Visibility.Visible; Motion.Enter(Sheet, 0, 72); Motion.Glide(BarBlock, 0, _ledeH); }
            else
            {
                Motion.Exit(Sheet, 0, 56, Motion.Normal, () => ViewModel?.IsFocused == true);
                Motion.Glide(BarBlock, 0, -_ledeH); Motion.Enter(Lede, 0, -6);
                if (vm.HasNext) Motion.Enter(NextCard, 0, 12);
            }
        }
        var t = vm.Toast ?? "";
        if (t != _toast)
        {
            var was = _toast; _toast = t;
            if (t.Length > 0)
            {
                ToastText.Text = t; UndoButton.Visibility = vm.CanUndo ? Visibility.Visible : Visibility.Collapsed;
                if (was.Length == 0) { ToastBox.Visibility = Visibility.Visible; Motion.Enter(ToastBox, 0, 18, Motion.Normal); }
            }
            else Motion.Exit(ToastBox, 0, 12, Motion.Fast, () => (ViewModel?.Toast ?? "").Length > 0);
        }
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
    void OnBack(object? sender, BackRequestedEventArgs e)
    {
        if (ViewModel?.IsFocused != true) return;
        e.Handled = true;
        ViewModel.CloseCommand.Execute(null);
    }
}
