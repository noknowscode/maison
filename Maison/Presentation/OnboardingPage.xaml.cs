using Maison.Controls;

namespace Maison.Presentation;

public sealed partial class OnboardingPage : Page
{
    public OnboardingViewModel? ViewModel { get; private set; }

    public OnboardingPage()
    {
        InitializeComponent();
        // xaml-lint: allow codebehind - typed view model for x:Bind, and the pool swing, which is view-only motion
        DataContextChanged += (_, _) =>
        {
            if (ViewModel != null) { ViewModel.PoolShown -= OnPool; ViewModel.PropertyChanged -= OnVm; }
            ViewModel = DataContext as OnboardingViewModel;
            if (ViewModel != null) { ViewModel.PoolShown += OnPool; ViewModel.PropertyChanged += OnVm; _shown = ViewModel.Step; }
            Bindings.Update();
        };
        SizeChanged += (_, e) => FitPanel(e.NewSize.Height);
    }

    // the option area keeps one height across the steps, so the island above never jumps between them, and that
    // height follows the window: about four tenths of it (380 on a 915-tall phone), never under 240 or over 440
    void FitPanel(double windowHeight)
    {
        var h = Math.Clamp(windowHeight * 0.415, 240, 440);
        StepPanel.Height = h; RevealList.MaxHeight = h - 50;
    }

    // a pool sits behind the house, so switching it on swings the island round to show it
    // xaml-lint: allow codebehind - view-only camera move on the island
    void OnPool(object? sender, EventArgs e) => Island.Face(215, 34);

    // view-only motion: a new step's title and options slide in the way you're going; a new kind of screen rises in
    static readonly string[] Building = { "type", "shape", "finish", "yard", "living", "name" };
    string? _shown;
    // xaml-lint: allow codebehind - view-only motion: step titles and panels slide the way you're going
    void OnVm(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        var step = ViewModel?.Step; if (step == null || step == _shown) return;
        var from = _shown; _shown = step;
        int a = Array.IndexOf(Building, from), b = Array.IndexOf(Building, step);
        if (a >= 0 && b >= 0) { var dx = b > a ? 20f : -20f; Motion.Enter(StepTitle, dx, 0); Motion.Enter(StepPanel, dx, 0); }
        else if (b >= 0) { Motion.Enter(StepTitle, 0, 8); Motion.Enter(StepPanel, 0, 14); }
        else if (step == "reveal") { Motion.Enter(RevealHead, 0, 8); Motion.Enter(RevealPanel, 0, 14); }
        else if (step == "welcome") Motion.Enter(WelcomePanel, 0, 8);
    }
}
