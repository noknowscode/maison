using System.Globalization;

namespace Hearth.Core.Health;

/// <summary>Plain phrases for amounts of time and money, as Hearth says them.</summary>
public static class Words
{
    static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-CA");
    static readonly string[] Small = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

    static string Num(int n) => n >= 0 && n < Small.Length ? Small[n] : n.ToString(En);

    /// <summary>A span of days: "today", "a day", "three days", "a week", "two weeks", "a month", "five months".</summary>
    public static string Span(int days)
    {
        days = Math.Abs(days);
        if (days == 0) return "today";
        if (days == 1) return "a day";
        if (days < 7) return Num(days) + " days";
        if (days < 11) return "a week";
        if (days < 28) return Num((int)Math.Round(days / 7.0)) + " weeks";
        if (days < 45) return "a month";
        if (days < 365) return Num((int)Math.Round(days / 30.44)) + " months";
        var y = (int)Math.Round(days / 365.25);
        return y == 1 ? "a year" : Num(y) + " years";
    }

    /// <summary>"due in two weeks", "due today", "a week overdue".</summary>
    public static string Due(int daysToDue) => daysToDue switch
    {
        0 => "due today",
        1 => "due tomorrow",
        > 1 => "due in " + Span(daysToDue),
        _ => Span(-daysToDue) + " overdue",
    };

    public static string Ago(int days) => days == 0 ? "today" : days == 1 ? "yesterday" : Span(days) + " ago";
    public static string Money(decimal amount) => amount.ToString(amount == Math.Round(amount) ? "$#,0" : "$#,0.00", En);
    public static string Date(DateOnly d) => d.ToString("MMM d", En);
    public static string Kwh(double kwh) => kwh.ToString("#,0", En) + " kWh";
    public static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
