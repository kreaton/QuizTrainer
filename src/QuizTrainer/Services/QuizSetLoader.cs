using System.IO.Compression;
using System.Text;
using System.Text.Json;
using QuizTrainer.Models;

namespace QuizTrainer.Services;

/// <summary>
/// Turns an uploaded .zip (quiz.json + images) or a bare .json file into a validated <see cref="QuizSet"/>.
/// Pure and synchronous so it can be unit-tested without a browser.
/// </summary>
public static class QuizSetLoader
{
    public const long MaxJsonBytes = 5L * 1024 * 1024;
    public const long MaxImageBytes = 10L * 1024 * 1024;
    public const long MaxTotalBytes = 200L * 1024 * 1024;
    public const int MaxEntries = 5000;
    public const int MaxQuestions = 5000;
    private const int MaxMessages = 40;

    private static readonly string[] PreferredNames = ["quiz.json", "quizset.json", "questions.json", "set.json"];

    private static readonly Dictionary<string, string> MimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".svg"] = "image/svg+xml",
        [".bmp"] = "image/bmp",
        [".avif"] = "image/avif",
    };

    public static LoadResult Load(byte[] data, string fileName)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        try
        {
            QuizSetDto? dto;
            Func<string?, string, string?> imageResolver;
            var sourceName = Path.GetFileNameWithoutExtension(fileName);

            if (LooksLikeZip(data))
            {
                using var stream = new MemoryStream(data, writable: false);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                var files = IndexZip(zip, errors);
                if (errors.Count > 0) return Fail(errors, warnings);

                var jsonPath = PickJson(files.Keys, errors);
                if (jsonPath is null) return Fail(errors, warnings);

                var jsonBytes = ReadEntry(files[jsonPath], MaxJsonBytes);
                dto = ParseJson(jsonBytes, jsonPath, errors);
                if (dto is null) return Fail(errors, warnings);

                imageResolver = CreateZipImageResolver(files, DirOf(jsonPath), warnings);
                return Finish(Build(dto, sourceName, imageResolver, errors, warnings), errors, warnings);
            }

            // A bare .json file: no images available.
            dto = ParseJson(data, fileName, errors);
            if (dto is null) return Fail(errors, warnings);

            imageResolver = (reference, context) =>
            {
                if (!string.IsNullOrWhiteSpace(reference))
                    warnings.Add($"{context}: image \"{reference}\" ignored because a bare .json file has no images. Upload a .zip to include pictures.");
                return null;
            };
            return Finish(Build(dto, sourceName, imageResolver, errors, warnings), errors, warnings);
        }
        catch (InvalidDataException ex)
        {
            errors.Add($"The file could not be read as a zip archive: {ex.Message}");
            return Fail(errors, warnings);
        }
    }

    // ------------------------------------------------------------------ zip

    private static bool LooksLikeZip(byte[] data) =>
        data.Length >= 4 && data[0] == 0x50 && data[1] == 0x4B; // "PK"

    private static Dictionary<string, ZipArchiveEntry> IndexZip(ZipArchive zip, List<string> errors)
    {
        var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        long declaredTotal = 0;

        foreach (var entry in zip.Entries)
        {
            var isDirectory = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            var path = NormalizePath(entry.FullName);
            if (isDirectory || path.Length == 0 || IsJunk(path)) continue;

            if (files.Count >= MaxEntries)
            {
                errors.Add($"The zip contains more than {MaxEntries} files.");
                return files;
            }
            declaredTotal += entry.Length;
            files[path] = entry;
        }

        if (declaredTotal > MaxTotalBytes)
            errors.Add($"The zip expands to more than {MaxTotalBytes / (1024 * 1024)} MB, which is not allowed.");
        return files;
    }

    /// <summary>Forward slashes, no leading "./" or "/", "." and ".." resolved (cannot climb above the root).</summary>
    internal static string NormalizePath(string path)
    {
        var parts = new List<string>();
        foreach (var seg in path.Replace('\\', '/').Split('/'))
        {
            if (seg.Length == 0 || seg == ".") continue;
            if (seg == "..")
            {
                if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                continue;
            }
            parts.Add(seg);
        }
        return string.Join('/', parts);
    }

    private static bool IsJunk(string path)
    {
        if (path.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) return true;
        var name = FileNameOf(path);
        return name.StartsWith("._", StringComparison.Ordinal)
            || name.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)
            || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);
    }

    private static string FileNameOf(string path) => path[(path.LastIndexOf('/') + 1)..];
    private static string DirOf(string path) { var i = path.LastIndexOf('/'); return i < 0 ? "" : path[..i]; }
    private static int Depth(string path) => path.Count(c => c == '/');

    private static string? PickJson(IEnumerable<string> paths, List<string> errors)
    {
        var candidates = paths
            .Where(p => p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                     && !p.EndsWith(".schema.json", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (candidates.Count == 0)
        {
            errors.Add("No .json file was found in the zip. Add your questions as quiz.json (next to your images folder).");
            return null;
        }

        var minDepth = candidates.Min(Depth);
        var shallow = candidates.Where(p => Depth(p) == minDepth).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        if (shallow.Count == 1) return shallow[0];

        var preferred = shallow.FirstOrDefault(p => PreferredNames.Contains(FileNameOf(p), StringComparer.OrdinalIgnoreCase));
        if (preferred is not null) return preferred;

        errors.Add($"The zip contains several .json files ({string.Join(", ", shallow.Take(5))}). Name the question file quiz.json.");
        return null;
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry, long maxBytes)
    {
        using var input = entry.Open();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > maxBytes)
                throw new InvalidDataException($"\"{entry.FullName}\" is larger than the allowed {maxBytes / (1024 * 1024)} MB.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static Func<string?, string, string?> CreateZipImageResolver(
        Dictionary<string, ZipArchiveEntry> files, string baseDir, List<string> warnings)
    {
        var cache = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        long decompressed = 0;

        return (reference, context) =>
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            var raw = reference.Trim();

            if (raw.Contains("://") || raw.StartsWith("//") || raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"{context}: \"{raw}\" is an external image. Only pictures inside the zip are supported.");
                return null;
            }

            var relative = NormalizePath(raw);
            var found = new[] { baseDir.Length > 0 ? $"{baseDir}/{relative}" : relative, relative }
                .FirstOrDefault(files.ContainsKey);
            if (found is null)
            {
                warnings.Add($"{context}: image \"{raw}\" was not found in the zip.");
                return null;
            }

            if (cache.TryGetValue(found, out var cached)) return cached;

            var ext = Path.GetExtension(found);
            if (!MimeTypes.TryGetValue(ext, out var mime))
            {
                warnings.Add($"{context}: \"{raw}\" has an unsupported image type (use png, jpg, gif, webp, svg, bmp or avif).");
                return cache[found] = null;
            }

            try
            {
                if (decompressed + files[found].Length > MaxTotalBytes)
                    throw new InvalidDataException("the combined size of the images is too large");
                var bytes = ReadEntry(files[found], MaxImageBytes);
                decompressed += bytes.Length;
                return cache[found] = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
            }
            catch (InvalidDataException ex)
            {
                warnings.Add($"{context}: image \"{raw}\" skipped: {ex.Message}");
                return cache[found] = null;
            }
        };
    }

    // ----------------------------------------------------------------- json

    private static QuizSetDto? ParseJson(byte[] bytes, string name, List<string> errors)
    {
        if (bytes.Length > MaxJsonBytes)
        {
            errors.Add($"\"{name}\" is larger than {MaxJsonBytes / (1024 * 1024)} MB.");
            return null;
        }

        bytes = ToUtf8(bytes);
        try
        {
            var dto = JsonSerializer.Deserialize(bytes, QuizJsonContext.Default.QuizSetDto);
            if (dto is null) errors.Add($"\"{name}\" is empty.");
            return dto;
        }
        catch (JsonException ex)
        {
            errors.Add($"\"{name}\" is not valid: {ex.Message}");
            return null;
        }
    }

    /// <summary>Handles UTF-8 BOM and the UTF-16 files that Windows PowerShell / Notepad can produce.</summary>
    private static byte[] ToUtf8(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return bytes[3..];
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.UTF8.GetBytes(Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.UTF8.GetBytes(Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2));
        return bytes;
    }

    // ---------------------------------------------------------------- build

    private static QuizSet? Build(
        QuizSetDto dto, string sourceName, Func<string?, string, string?> image,
        List<string> errors, List<string> warnings)
    {
        var title = dto.Title?.Trim();
        if (string.IsNullOrEmpty(title))
        {
            title = string.IsNullOrWhiteSpace(sourceName) ? "Untitled set" : sourceName;
            warnings.Add("The set has no \"title\"; using the file name instead.");
        }

        var timer = BuildTimer(dto.Timer, errors);

        int? pass = null;
        if (dto.Settings?.PassPercent is { } pp)
        {
            if (pp is > 0 and <= 100) pass = (int)Math.Round(pp);
            else warnings.Add("settings.passPercent must be between 1 and 100; ignored.");
        }

        var source = dto.Questions ?? [];
        if (source.Count == 0) errors.Add("The set has no questions (\"questions\" is missing or empty).");
        if (source.Count > MaxQuestions) errors.Add($"The set has more than {MaxQuestions} questions.");

        var questions = new List<Question>();
        var ignoredTimeSeconds = 0;

        for (var i = 0; i < Math.Min(source.Count, MaxQuestions); i++)
        {
            var q = BuildQuestion(source[i], i + 1, image, timer, errors, warnings, ref ignoredTimeSeconds);
            if (q is not null) questions.Add(q);
        }

        if (ignoredTimeSeconds > 0)
            warnings.Add($"{ignoredTimeSeconds} question(s) have \"timeSeconds\" but the set has no perQuestion timer; those values are ignored.");

        if (errors.Count > 0) return null;

        return new QuizSet
        {
            Title = title,
            Description = Clean(dto.Description),
            Author = Clean(dto.Author),
            Version = Clean(dto.Version),
            Timer = timer,
            ShuffleQuestions = dto.Settings?.ShuffleQuestions ?? true,
            ShuffleChoices = dto.Settings?.ShuffleChoices ?? true,
            PassPercent = pass,
            Questions = questions,
            Warnings = warnings,
        };
    }

    private static TimerConfig? BuildTimer(TimerDto? t, List<string> errors)
    {
        if (t is null) return null;

        var key = (t.Mode ?? "perQuestion").Replace("-", "").Replace("_", "").Replace(" ", "").ToLowerInvariant();
        TimerMode? mode = key switch
        {
            "perquestion" or "question" or "each" => TimerMode.PerQuestion,
            "total" or "overall" or "session" => TimerMode.Total,
            _ => null
        };

        if (mode is null)
        {
            errors.Add($"timer.mode must be \"perQuestion\" or \"total\" (found \"{t.Mode}\").");
            return null;
        }
        if (t.Seconds is not > 0 || t.Seconds > 86400)
        {
            errors.Add("timer.seconds must be a positive number of seconds (at most 86400).");
            return null;
        }
        return new TimerConfig(mode.Value, (int)Math.Round(t.Seconds.Value));
    }

    private static Question? BuildQuestion(
        QuestionDto qd, int number, Func<string?, string, string?> image, TimerConfig? timer,
        List<string> errors, List<string> warnings, ref int ignoredTimeSeconds)
    {
        var text = qd.Question?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            errors.Add($"Question {number}: \"question\" is missing or empty.");
            return null;
        }

        var label = $"Question {number} (\"{Truncate(text, 40)}\")";
        var errorsBefore = errors.Count;
        var answers = (qd.Answer ?? []).Select(a => a?.Trim() ?? "").Where(a => a.Length > 0).ToList();
        var choices = new List<Choice>();
        var flagged = false;

        if (qd.Choices is { Count: > 0 } choiceDtos)
        {
            if (choiceDtos.Count < 2) errors.Add($"{label}: needs at least two choices.");
            flagged = choiceDtos.Any(c => c.Correct == true);

            for (var j = 0; j < choiceDtos.Count; j++)
            {
                var c = choiceDtos[j];
                var ctext = c.Text?.Trim();
                if (string.IsNullOrEmpty(ctext)) ctext = null;
                var url = image(c.Image, $"{label}, choice {j + 1}");

                if (ctext is null && url is null)
                {
                    errors.Add($"{label}: choice {j + 1} has no text and no usable image.");
                    continue;
                }

                var correct = c.Correct == true
                    || (!flagged && ctext is not null && answers.Any(a => a.Equals(ctext, StringComparison.OrdinalIgnoreCase)));
                choices.Add(new Choice(ctext, url, correct));
            }

            if (!flagged)
            {
                foreach (var a in answers)
                {
                    if (!choices.Any(c => c.Text is not null && c.Text.Equals(a, StringComparison.OrdinalIgnoreCase)))
                        errors.Add($"{label}: answer \"{Truncate(a, 40)}\" does not match any choice (compare spelling, or mark the choice with \"correct\": true).");
                }
                if (answers.Count == 0)
                    errors.Add($"{label}: no correct choice. Set \"answer\" to the text of the right choice, or add \"correct\": true to it.");
            }

            var texts = choices.Where(c => c.Text is not null).Select(c => c.Text!.ToLowerInvariant()).ToList();
            if (texts.Count != texts.Distinct().Count())
                warnings.Add($"{label}: two choices have identical text.");
        }
        else if (answers.Count == 0)
        {
            errors.Add($"{label}: needs an \"answer\" (or \"choices\" with a correct one).");
        }

        // What the back of the card shows.
        string answerText;
        if (choices.Count > 0 && !flagged)
            answerText = string.Join("\n", choices.Where(c => c.IsCorrect).Select(c => c.Text ?? "(see picture)"));
        else if (answers.Count > 0)
            answerText = string.Join("\n", answers);
        else
            answerText = string.Join("\n", choices.Where(c => c.IsCorrect).Select(c => c.Text ?? "(see picture)"));

        int? timeSeconds = null;
        if (qd.TimeSeconds is { } ts)
        {
            if (ts <= 0 || ts > 86400) errors.Add($"{label}: timeSeconds must be a positive number of seconds.");
            else if (timer?.Mode == TimerMode.PerQuestion) timeSeconds = (int)Math.Round(ts);
            else ignoredTimeSeconds++;
        }

        var questionImage = image(qd.Image, $"{label}, image");
        var answerImage = image(qd.AnswerImage, $"{label}, answerImage");

        if (errors.Count > errorsBefore) return null;

        return new Question
        {
            Number = number,
            Text = text,
            Code = string.IsNullOrWhiteSpace(qd.Code) ? null : qd.Code.Trim('\r', '\n').TrimEnd(),
            ImageUrl = questionImage,
            Choices = choices,
            AnswerText = answerText,
            AnswerImageUrl = answerImage,
            Explanation = Clean(qd.Explanation),
            Category = Clean(qd.Category) ?? "General",
            TimeSeconds = timeSeconds,
            FixedOrder = qd.FixedOrder ?? false,
        };
    }

    // -------------------------------------------------------------- helpers

    private static LoadResult Finish(QuizSet? set, List<string> errors, List<string> warnings) =>
        errors.Count > 0 || set is null ? Fail(errors, warnings) : new LoadResult { Set = set, Warnings = Cap(warnings) };

    private static LoadResult Fail(List<string> errors, List<string> warnings) =>
        new() { Errors = Cap(errors), Warnings = Cap(warnings) };

    private static List<string> Cap(List<string> messages) =>
        messages.Count <= MaxMessages
            ? [.. messages]
            : [.. messages.Take(MaxMessages), $"... and {messages.Count - MaxMessages} more."];

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string Truncate(string s, int max)
    {
        s = s.ReplaceLineEndings(" ");
        return s.Length <= max ? s : s[..(max - 1)] + "…";
    }
}
