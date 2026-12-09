using System.Windows.Input;
using Microsoft.UI.Xaml.Media;

namespace Maison.Models;

/// <summary>One choice in a row of chips or swatches.</summary>
public sealed record OptionView(string Label, bool IsOn, ICommand Pick, Brush? Swatch = null, string? Icon = null)
{
    public object Self => this;
    public bool HasSwatch => Swatch != null;
    public bool HasIcon => !string.IsNullOrEmpty(Icon);
    public string Aria => Label + (IsOn ? ", selected" : "");
}

/// <summary>A labelled group of options: chips (Kind "seg"), colour swatches ("swatch") or a number stepper ("stepper").</summary>
public sealed record GroupView(string Label, string Kind, IReadOnlyList<OptionView> Options, int Columns = 3, string StepValue = "", ICommand? Dec = null, ICommand? Inc = null)
{
    public bool IsSeg => Kind == "seg";
    public bool IsSwatch => Kind == "swatch";
    public bool IsStepper => Kind == "stepper";
}

public sealed partial record TileView(string Key, string Label, string Blurb, HomeParams Thumb, bool IsOn, ICommand Pick);

public sealed record RevealLine(string Part, string Name, string Detail);
public sealed record RevealGroup(string Title, IReadOnlyList<RevealLine> Lines);

/// <summary>A segment of a bar: a domain in the Home bar, or an item in a domain's bar.
/// Empty marks a domain with nothing to measure yet (a new home's Projects): drawn as a bare track, still tappable.</summary>
public sealed partial record SegView(string Key, string Label, double Share, double Score, bool Hot = false, bool Empty = false, string? Aria = null);

/// <summary>One row in a domain sheet. Needs marks a row that would qualify for Next (counted, scoring under 90):
/// only those get the filled ink action, so the one that needs you stands out (L1).</summary>
public sealed partial record RowView(string Id, string Name, string Status, string Counts, string Action, double Progress, bool Overdue, ICommand Act, ICommand Edit, bool Orphan = false, bool Needs = false)
{
    public bool HasAction => Action.Length > 0;
    public bool ShowInk => HasAction && Needs;
    public bool ShowGhost => HasAction && !Needs;
    public string Aria => Counts.Length > 0 ? $"{Name}, {Status}, {Counts}" : $"{Name}, {Status}";
}

public sealed partial record StepView(string Id, string Text, bool Done, ICommand Toggle, ICommand Remove);

public static class Ui
{
    /// <summary>Joins a sentence's last two words with a no-break space, so a wrapped heading never ends on one short word
    /// alone ("overdue." on its own line).</summary>
    public static string Glue(string s)
    {
        var at = s.LastIndexOf(' ');
        return at > 0 && s.Length - at - 1 <= 10 && s.Count(c => c == ' ') >= 3 ? s[..at] + "\u00A0" + s[(at + 1)..] : s;
    }
    public static Visibility Vis(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility Not(bool on) => on ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility Has(string? s) => string.IsNullOrEmpty(s) ? Visibility.Collapsed : Visibility.Visible;
    public static double DotOn(int step, int i) => i <= step ? 1 : 0.22;
    public static string Up(string s) => s.ToUpperInvariant();
    public static Visibility Pos(double v) => v > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>A label's margin to sit just under a line drawn at y, on the 20 pt keylines.</summary>
    public static Thickness Below(double y) => new(20, y + 4, 20, 0);
    public static bool Neg(bool v) => !v;
    public static Brush FromSk(SkiaSharp.SKColor c) => new SolidColorBrush(Windows.UI.Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue));

    /// <summary>A domain's wash (WashCareBrush, ...) for the given light, read from the theme dictionaries in the
    /// app's merged resources: the sheet's metric card is one card whose fill follows the domain.</summary>
    public static Brush? Wash(string domain, bool night) => Find(Application.Current.Resources, night ? "Dark" : "Light", $"Wash{domain}Brush") as Brush;

    static object? Find(ResourceDictionary d, string theme, string key)
    {
        if (d.ThemeDictionaries.TryGetValue(theme, out var t) && t is ResourceDictionary td && td.TryGetValue(key, out var v)) return v;
        foreach (var m in d.MergedDictionaries) if (Find(m, theme, key) is { } found) return found;
        return null;
    }
}

/// <summary>bool to Visibility, for bindings to another element's property.</summary>
public sealed class VisConverter : Microsoft.UI.Xaml.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) => value is true ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, string language) => value is Visibility.Visible;
}

/// <summary>bool to Visibility, inverted.</summary>
public sealed class NotVisConverter : Microsoft.UI.Xaml.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, string language) => value is Visibility.Collapsed;
}
