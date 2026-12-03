namespace Hearth.Presentation;

public partial record MainModel
{
    public MainModel(
        IOptions<AppConfig> appInfo,
        INavigator navigator)
    {
        Title = "Main";
        Title += $" - {appInfo?.Value?.Environment}";
    }

    public string? Title { get; }


}
