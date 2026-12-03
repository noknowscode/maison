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
            if (ViewModel != null) ViewModel.PoolShown -= OnPool;
            ViewModel = DataContext as OnboardingViewModel;
            if (ViewModel != null) ViewModel.PoolShown += OnPool;
            Bindings.Update();
        };
    }

    // a pool sits behind the house, so switching it on swings the island round to show it
    void OnPool(object? sender, EventArgs e) => Island.Face(215, 34);
}
