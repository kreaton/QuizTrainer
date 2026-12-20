using System.Globalization;

namespace QuizTrainer.Services;

public static class FormatTime
{
    /// <summary>A number for use inside CSS (always a dot, never a comma), clamped to 0-100.</summary>
    public static string Pct(double value) =>
        Math.Clamp(value, 0, 100).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>"7:05" or "1:02:03".</summary>
    public static string Clock(double totalSeconds)
    {
        var s = (int)Math.Max(0, Math.Ceiling(totalSeconds));
        var h = s / 3600;
        var m = s % 3600 / 60;
        var sec = s % 60;
        return h > 0 ? $"{h}:{m:00}:{sec:00}" : $"{m}:{sec:00}";
    }

    /// <summary>"12 s" or "3 min 05 s".</summary>
    public static string Spent(TimeSpan t)
    {
        var s = (int)Math.Round(t.TotalSeconds);
        return s < 60 ? $"{s} s" : $"{s / 60} min {s % 60:00} s";
    }
}
