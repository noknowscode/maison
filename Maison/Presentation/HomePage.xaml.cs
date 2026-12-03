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
    }

    bool _listening;
    void OnVm(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Listen(ViewModel?.IsFocused == true);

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
