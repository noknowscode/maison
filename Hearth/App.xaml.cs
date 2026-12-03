using System.Diagnostics.CodeAnalysis;
using Uno.Resizetizer;

namespace Hearth;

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
                    services.AddSingleton<HearthStore>();
                    services.AddSingleton<Clock>();
                })
                .UseNavigation(RegisterRoutes));
        MainWindow = builder.Window;

#if DEBUG
        // headless runs (screenshots in CI) set APP_NO_HOTDESIGN=1: UseStudio can hold the window without a dev server
        if (Environment.GetEnvironmentVariable("APP_NO_HOTDESIGN") != "1") MainWindow.UseStudio();
#endif
        MainWindow.SetWindowIcon();
#if DEBUG
        if (Environment.GetEnvironmentVariable("HEARTH_DIAG") == "1")
        {
            foreach (var make in new Func<object>[] { () => new OnboardingPage(), () => new HomePage() })
                try { make(); File.AppendAllText("/tmp/hearth-diag.txt", "ok\n"); } catch (Exception ex) { File.AppendAllText("/tmp/hearth-diag.txt", ex + "\n----\n"); }
        }
#endif

        // a saved home opens straight to it; otherwise onboarding builds one
        Host = await MainWindow.InitializeNavigationAsync(
            () => Task.FromResult(builder.Build()),
            initialNavigate: async (services, navigator) =>
            {
                var store = services.GetRequiredService<HearthStore>();
#if DEBUG
                // verification runs: start fresh, or from one of the spec's test homes
                if (Environment.GetEnvironmentVariable("HEARTH_RESET") == "1") store.Forget();
                if (DemoProfiles.FromEnvironment(services.GetRequiredService<Clock>().Today) is { } demo) store.Save(demo);
#endif
                await navigator.NavigateRouteAsync(this, store.HasHome ? "Home" : "Onboarding");
            });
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
