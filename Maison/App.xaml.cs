using System.Diagnostics.CodeAnalysis;
using Uno.Resizetizer;

namespace Maison;

public partial class App : Application
{
    public App() => InitializeComponent();

    protected Window? MainWindow { get; private set; }
    /// <summary>The UI thread's queue: view models are created off it by navigation.</summary>
    public static Microsoft.UI.Dispatching.DispatcherQueue? Ui { get; private set; }
    protected IHost? Host { get; private set; }

    [SuppressMessage("Trimming", "IL2026", Justification = "Uno.Extensions APIs are used in a trim-safe way here, as in the template.")]
    protected async override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        var builder = this.CreateBuilder(args)
            .UseToolkitNavigation()
            .Configure(host => host
#if DEBUG
                .UseEnvironment(Environments.Development)
#endif
                .UseLogging(configure: (context, logBuilder) =>
                    logBuilder.SetMinimumLevel(context.HostingEnvironment.IsDevelopment() ? LogLevel.Information : LogLevel.Warning).CoreLogLevel(LogLevel.Warning),
                    enableUnoLogging: true)
                .UseConfiguration(configure: configBuilder => configBuilder.EmbeddedSource<App>().Section<AppConfig>())
                .UseThemeSwitching()
                .ConfigureServices((context, services) =>
                {
                    services.AddSingleton<MaisonStore>();
                    services.AddSingleton<Clock>();
                })
                .UseNavigation(RegisterRoutes));
        MainWindow = builder.Window;

#if DEBUG
        // headless runs (screenshots in CI) set APP_NO_HOTDESIGN=1: UseStudio can hold the window without a dev server
        if (Environment.GetEnvironmentVariable("APP_NO_HOTDESIGN") != "1") MainWindow.UseStudio();
#endif
        MainWindow.SetWindowIcon();

        // a saved home opens straight to it; otherwise onboarding builds one
        Host = await MainWindow.InitializeNavigationAsync(
            () => Task.FromResult(builder.Build()),
            initialNavigate: async (services, navigator) =>
            {
                var store = services.GetRequiredService<MaisonStore>();
#if DEBUG
                // verification runs: start fresh, or from one of the spec's test homes
                if (Environment.GetEnvironmentVariable("MAISON_RESET") == "1") store.Forget();
                if (DemoProfiles.FromEnvironment(services.GetRequiredService<Clock>().Today) is { } demo) store.Save(demo);
#endif
                await navigator.NavigateRouteAsync(this, store.HasHome ? "Home" : "Onboarding");
            });

#if DEBUG
        // screen recordings under a virtual display: island redraws alone weren't always put on screen there (N1, drags),
        // so MAISON_KEEPALIVE=1 nudges the window's opacity every frame to make each frame reach the screen. Leave it off
        // when checking the app: with it on, content swapped by a visibility change (a form replacing the domain view)
        // can stay unpainted (measured 2026-12-08: 1 in 6 forms painted with it, 6 in 6 without)
        if (Environment.GetEnvironmentVariable("MAISON_KEEPALIVE") == "1" && MainWindow.Content is UIElement root)
        {
            var keep = Ui.CreateTimer(); keep.Interval = TimeSpan.FromMilliseconds(16);
            var odd = false; keep.Tick += (_, _) => { odd = !odd; root.Opacity = odd ? 0.999 : 1.0; };
            keep.Start();
        }
#endif
    }

    static void RegisterRoutes(IViewRegistry views, IRouteRegistry routes)
    {
        views.Register(
            new ViewMap<OnboardingPage, OnboardingViewModel>(),
            new ViewMap<HomePage, HomeViewModel>());
        routes.Register(
            new RouteMap("Onboarding", View: views.FindByViewModel<OnboardingViewModel>()),
            new RouteMap("Home", View: views.FindByViewModel<HomeViewModel>()));
    }
}
