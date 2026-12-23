using System.Text.Json;

namespace QuizTrainer.Services;

/// <summary>A question set offered in the sample list.</summary>
public sealed record Sample(string Name, Uri Url);

/// <summary>
/// Reads the list of samples, samples/samples.json:
/// <code>{ "samples": [ { "name": "Shown in the list", "url": "my-set.zip" } ] }</code>
/// A url without a host is relative to the list itself; a full address loads the set from another site
/// (which must allow it, see QuizUrl).
/// </summary>
public static class SampleList
{
    public const string Path = "samples/samples.json";

    public static IReadOnlyList<Sample> Parse(string json, Uri listUri, List<string>? problems = null)
    {
        var list = new List<Sample>();
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            problems?.Add(ex.Message);
            return list;
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("samples", out var inner)) root = inner;
            if (root.ValueKind != JsonValueKind.Array)
            {
                problems?.Add("Expected { \"samples\": [ ... ] }.");
                return list;
            }

            var n = 0;
            foreach (var item in root.EnumerateArray())
            {
                n++;
                var name = Text(item, "name");
                var url = Text(item, "url");
                if (name is null || url is null)
                {
                    problems?.Add($"Sample {n} needs a \"name\" and a \"url\".");
                    continue;
                }
                if (QuizUrl.Parse(url, listUri.AbsoluteUri) is not { } uri)
                {
                    problems?.Add($"Sample {n}: \"{url}\" is not a web address.");
                    continue;
                }
                list.Add(new Sample(name, uri));
            }
        }
        return list;
    }

    /// <summary>The list next to the app, or an empty list when it can't be read.</summary>
    public static async Task<IReadOnlyList<Sample>> LoadAsync(HttpClient http, string baseUri)
    {
        var listUri = new Uri(new Uri(baseUri), Path);
        try
        {
            // The version in the address keeps the browser from reusing the list of an earlier version of the app.
            var versioned = new Uri($"{listUri.AbsoluteUri}?v={Uri.EscapeDataString($"{BuildInfo.Version}-{BuildInfo.Commit}")}");
            return Parse(await http.GetStringAsync(versioned), listUri);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return [];
        }
    }

    private static string? Text(JsonElement item, string property) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;
}
