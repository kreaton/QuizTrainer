using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace QuizTrainer.Services;

public sealed record LanguageInfo(string Code, string Name);

/// <summary>
/// The interface texts in the chosen language. Every language is a file in the Languages folder
/// (en.json, da.json, ...) built into the app; to add one, copy en.json, translate the values and
/// set "_name" to the language's own name. A text missing from a file falls back to English.
/// </summary>
public sealed class Texts
{
    public const string Fallback = "en";
    private const string ResourcePrefix = "QuizTrainer.Languages.";

    private static readonly Dictionary<string, Dictionary<string, string>> All = LoadAll();

    /// <summary>The languages there are files for: English first, then by name.</summary>
    public static IReadOnlyList<LanguageInfo> Languages { get; } = All
        .Select(kv => new LanguageInfo(kv.Key, kv.Value.GetValueOrDefault("_name") ?? kv.Key))
        .OrderBy(l => l.Code != Fallback).ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>English, for code that runs without the app's services (tests, defaults).</summary>
    public static Texts English { get; } = new();

    private Dictionary<string, string> _current = All[Fallback];

    public Texts(string? language = null) => Apply(language);

    public string Language { get; private set; } = Fallback;

    /// <summary>Raised after <see cref="Use"/> switched to another language.</summary>
    public event Action? Changed;

    /// <summary>Switches language ("da", "da-DK", ...). Unknown codes mean English.</summary>
    public void Use(string? language)
    {
        var before = Language;
        Apply(language);
        if (Language != before) Changed?.Invoke();
    }

    /// <summary>The supported language code for a browser language like "da-DK", or null.</summary>
    public static string? Match(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return null;
        var code = language.Trim().ToLowerInvariant();
        if (All.ContainsKey(code)) return code;
        var dash = code.IndexOfAny(['-', '_']);
        return dash > 0 && All.ContainsKey(code[..dash]) ? code[..dash] : null;
    }

    private void Apply(string? language)
    {
        Language = Match(language) ?? Fallback;
        _current = All[Language];
    }

    /// <summary>The text for <paramref name="key"/>; the key itself when no language has it.</summary>
    public string this[string key] =>
        _current.TryGetValue(key, out var s) || All[Fallback].TryGetValue(key, out s) ? s : key;

    /// <summary>The text with {0}, {1}... filled in. Without arguments the text is used as written, so it may contain { and }.</summary>
    public string F(string key, params object?[] args) =>
        args.Length == 0 ? this[key] : string.Format(CultureInfo.InvariantCulture, this[key], args);

    /// <summary>"key.one" when <paramref name="count"/> is 1, otherwise "key.other"; {0} is the count.</summary>
    public string N(string key, int count, params object?[] more) =>
        F(key + (count == 1 ? ".one" : ".other"), [count, .. more]);

    /// <summary>A text that contains HTML (only the app's own files do); the arguments are encoded.</summary>
    public MarkupString Html(string key, params object?[] args) =>
        new(F(key, args.Select(a => (object?)WebUtility.HtmlEncode(a?.ToString())).ToArray()));

    /// <summary>All keys of a language file (for checks that the translations are complete).</summary>
    public static IReadOnlyCollection<string> Keys(string language) => All[language].Keys;

    private static Dictionary<string, Dictionary<string, string>> LoadAll()
    {
        var assembly = typeof(Texts).Assembly;
        var all = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            var code = name[ResourcePrefix.Length..^".json".Length].ToLowerInvariant();
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            all[code] = doc.RootElement.EnumerateObject()
                .Where(p => p.Value.ValueKind == JsonValueKind.String)
                .ToDictionary(p => p.Name, p => p.Value.GetString()!);
        }
        if (!all.ContainsKey(Fallback)) throw new InvalidOperationException("Languages/en.json is missing from the build.");
        return all;
    }
}
