using System.Text.Json;
using Windows.Storage;

namespace Maison.Services;

/// <summary>Today's date for the app. OffsetDays lets the prototype look ahead (Settings: "Preview later").</summary>
public sealed class Clock
{
    public int OffsetDays { get; set; }
    public DateOnly Today => DateOnly.FromDateTime(DateTime.Now).AddDays(OffsetDays);
}

/// <summary>The one writer of Maison's state: holds it, tells listeners when it changes, saves it as JSON in the app's local folder.</summary>
public sealed class MaisonStore
{
    readonly string _path;
    readonly ILogger<MaisonStore> _log;
    public MaisonStore(ILogger<MaisonStore> log)
    {
        _log = log;
        _path = Path.Combine(ApplicationData.Current.LocalFolder.Path, "maison.json");
        State = Load();
    }

    public MaisonState State { get; private set; }
    public bool HasHome => State.Home != null;
    public event EventHandler? Changed;
    /// <summary>A one-line note for the next screen ("Added: hedge trim. Removed: pool care.").</summary>
    public string? Note { get; set; }

    public void Save(MaisonState next)
    {
        State = next;
        Changed?.Invoke(this, EventArgs.Empty);
        try { File.WriteAllText(_path, JsonSerializer.Serialize(next, MaisonJson.Default.MaisonState)); }
        catch (Exception ex) { _log.LogWarning(ex, "Could not save Maison state"); }
    }

    public void Forget() { Save(new MaisonState()); try { File.Delete(_path); } catch (IOException) { } }

    MaisonState Load()
    {
        try
        {
            if (File.Exists(_path)) return JsonSerializer.Deserialize(File.ReadAllText(_path), MaisonJson.Default.MaisonState) ?? new MaisonState();
        }
        catch (Exception ex) { _log.LogWarning(ex, "Saved Maison state could not be read; starting fresh"); }
        return new MaisonState();
    }
}
