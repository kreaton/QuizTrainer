namespace QuizTrainer.Services;

/// <summary>Web addresses of question sets: what the user typed, or the <c>?zip=</c> parameter of the page.</summary>
public static class QuizUrl
{
    public const string Parameter = "zip";

    /// <summary>The value of <c>?zip=</c> in the page address, or null.</summary>
    public static string? FromPage(string pageUri)
    {
        var query = new Uri(pageUri).Query.TrimStart('?');
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0 && part[..eq].Equals(Parameter, StringComparison.OrdinalIgnoreCase))
            {
                // '+' is left alone: in a link it is far more often part of a file name than a space.
                var value = Uri.UnescapeDataString(part[(eq + 1)..]).Trim();
                return value.Length > 0 ? value : null;
            }
        }
        return null;
    }

    /// <summary>The address that opens the app with <paramref name="zip"/> loaded.</summary>
    /// A file under the app itself is linked by its relative path (?zip=samples/x.zip), which also works on a copy of the app elsewhere.
    public static string PageLink(string baseUri, Uri zip)
    {
        var value = zip.AbsoluteUri.StartsWith(baseUri, StringComparison.OrdinalIgnoreCase) && zip.AbsoluteUri.Length > baseUri.Length
            ? zip.AbsoluteUri[baseUri.Length..]
            : zip.AbsoluteUri;
        return $"{baseUri}?{Parameter}={Uri.EscapeDataString(value)}";
    }

    /// <summary>
    /// Accepts a full address, one without "https://", or a path relative to the app ("samples/lotr.zip").
    /// Returns null when it is not a usable web address.
    /// </summary>
    public static Uri? Parse(string? text, string baseUri)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return null;

        var app = new Uri(baseUri);
        if (!text.Contains("://"))
        {
            var slash = text.IndexOf('/');
            if (slash > 0 && text[..slash].Contains('.') && text[0] != '.') text = "https://" + text;
        }

        if (!Uri.TryCreate(app, text, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return null;

        // Browsers block http downloads from an https page, so try the secure address instead.
        if (app.Scheme == Uri.UriSchemeHttps && uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback)
            uri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = uri.IsDefaultPort ? -1 : uri.Port }.Uri;

        return GitHubRaw(uri);
    }

    /// <summary>
    /// GitHub's own file pages can't be read from another site; raw.githubusercontent.com can.
    /// https://github.com/{owner}/{repo}/blob|raw/{ref}/{path}
    /// </summary>
    private static Uri GitHubRaw(Uri uri)
    {
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)) return uri;
        var p = uri.AbsolutePath.Trim('/').Split('/', 4);
        return p.Length == 4 && p[2] is ("blob" or "raw")
            ? new Uri($"https://raw.githubusercontent.com/{p[0]}/{p[1]}/{p[3]}")
            : uri;
    }

    /// <summary>The file name in the address, for messages and as fallback title.</summary>
    public static string FileName(Uri uri)
    {
        var name = Uri.UnescapeDataString(uri.Segments[^1].Trim('/'));
        return name.Length > 0 ? name : uri.Host;
    }

    /// <summary>Downloads the file. Throws <see cref="IOException"/> with a message meant for the user.</summary>
    public static async Task<byte[]> DownloadAsync(HttpClient http, Uri uri, long maxBytes, Texts? texts = null)
    {
        var t = texts ?? Texts.English;
        HttpResponseMessage response;
        try
        {
            response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // The browser hides the reason, so name the likely ones.
            throw new IOException(t.F("url.noAnswer", uri.Host), ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new IOException(t.F(response.StatusCode == System.Net.HttpStatusCode.NotFound ? "url.notFound" : "url.status", uri.Host, (int)response.StatusCode));
            if (response.Content.Headers.ContentType?.MediaType == "text/html")
                throw new IOException(t["url.webPage"]);
            if (response.Content.Headers.ContentLength > maxBytes) throw TooBig(maxBytes, t);

            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync();
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int n;
                while ((n = await stream.ReadAsync(chunk)) > 0)
                {
                    if (buffer.Length + n > maxBytes) throw TooBig(maxBytes, t);
                    buffer.Write(chunk, 0, n);
                }
                return buffer.ToArray();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                throw new IOException(t.F("url.interrupted", uri.Host), ex);
            }
        }
    }

    private static IOException TooBig(long maxBytes, Texts t) => new(t.F("url.tooBig", maxBytes / (1024 * 1024)));
}
