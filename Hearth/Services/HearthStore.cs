using System.Text.Json;
using Windows.Storage;

namespace Hearth.Services;

/// <summary>Today's date for the app. OffsetDays lets the prototype look ahead (Settings: "Preview later").</summary>
public sealed class Clock
{
    public int OffsetDays { get; set; }
    public DateOnly Today => DateOnly.FromDateTime(DateTime.Now).AddDays(OffsetDays);
}

/// <summary>The one writer of Hearth's state: holds it, tells listeners when it changes, saves it as JSON in the app's local folder.</summary>
public sealed class HearthStore
{
    readonly string _path;
    readonly ILogger<HearthStore> _log;
    public HearthStore(ILogger<HearthStore> log)
    {
        _log = log;
        _path = Path.Combine(ApplicationData.Current.LocalFolder.Path, "hearth.json");
        State = Load();
    }

    public HearthState State { get; private set; }
    public bool HasHome => State.Home != null;
    public event EventHandler? Changed;
    /// <summary>A one-line note for the next screen ("Added: hedge trim. Removed: pool care.").</summary>
    public string? Note { get; set; }

    public void Save(HearthState next)
    {
        State = next;
        Changed?.Invoke(this, EventArgs.Empty);
        try { File.WriteAllText(_path, JsonSerializer.Serialize(next, HearthJson.Default.HearthState)); }
        catch (Exception ex) { _log.LogWarning(ex, "Could not save Hearth state"); }
    }

    public void Forget() { Save(new HearthState()); try { File.Delete(_path); } catch (IOException) { } }

    HearthState Load()
    {
        try
        {
            if (File.Exists(_path)) return JsonSerializer.Deserialize(File.ReadAllText(_path), HearthJson.Default.HearthState) ?? new HearthState();
        }
        catch (Exception ex) { _log.LogWarning(ex, "Saved Hearth state could not be read; starting fresh"); }
        return new HearthState();
    }
}
