using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuizTrainer.Models;

// ---------------------------------------------------------------------------
// DTOs: the exact shape of the JSON file an author writes. Everything is
// nullable so that a missing field produces a friendly validation message
// from QuizSetLoader instead of a serializer exception.
// ---------------------------------------------------------------------------

public sealed class QuizSetDto
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Author { get; set; }
    public string? Version { get; set; }
    public TimerDto? Timer { get; set; }
    public SettingsDto? Settings { get; set; }
    public List<QuestionDto>? Questions { get; set; }
}

public sealed class TimerDto
{
    /// <summary>"perQuestion" or "total".</summary>
    public string? Mode { get; set; }
    public double? Seconds { get; set; }
}

public sealed class SettingsDto
{
    public bool? ShuffleQuestions { get; set; }
    public bool? ShuffleChoices { get; set; }
    public double? PassPercent { get; set; }
}

public sealed class QuestionDto
{
    public string? Question { get; set; }
    public string? Code { get; set; }
    /// <summary>One picture or a list of them; each is a path or { "image": "...", "caption": "..." }.</summary>
    [JsonConverter(typeof(PictureListConverter))]
    public List<PictureDto>? Image { get; set; }

    /// <summary>Same as <see cref="Image"/>; both may be used, "image" comes first.</summary>
    [JsonConverter(typeof(PictureListConverter))]
    public List<PictureDto>? Images { get; set; }

    [JsonConverter(typeof(ChoiceListConverter))]
    public List<ChoiceDto>? Choices { get; set; }

    /// <summary>A string, or an array of strings (several correct answers).</summary>
    [JsonConverter(typeof(StringListConverter))]
    public List<string>? Answer { get; set; }

    [JsonConverter(typeof(PictureListConverter))]
    public List<PictureDto>? AnswerImage { get; set; }

    [JsonConverter(typeof(PictureListConverter))]
    public List<PictureDto>? AnswerImages { get; set; }
    public string? Explanation { get; set; }
    public string? Category { get; set; }
    public double? TimeSeconds { get; set; }
    public bool? FixedOrder { get; set; }
}

public sealed class ChoiceDto
{
    public string? Text { get; set; }
    public string? Image { get; set; }
    public bool? Correct { get; set; }
}

public sealed class PictureDto
{
    public string? Image { get; set; }
    public string? Caption { get; set; }
}

// ---------------------------------------------------------------------------
// Converters that make hand-written files forgiving.
// ---------------------------------------------------------------------------

/// <summary>Accepts "text" or ["text", "text"].</summary>
public sealed class StringListConverter : JsonConverter<List<string>>
{
    public override List<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return null;
            case JsonTokenType.String:
                return [reader.GetString() ?? ""];
            case JsonTokenType.StartArray:
                var list = new List<string>();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (reader.TokenType != JsonTokenType.String)
                        throw new JsonException("\"answer\" must be text or a list of text.");
                    list.Add(reader.GetString() ?? "");
                }
                return list;
            default:
                throw new JsonException("\"answer\" must be text or a list of text.");
        }
    }

    public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var s in value) writer.WriteStringValue(s);
        writer.WriteEndArray();
    }
}

/// <summary>Accepts choices written as plain strings or as { text, image, correct } objects (mixed is fine).</summary>
public sealed class ChoiceListConverter : JsonConverter<List<ChoiceDto>>
{
    public override List<ChoiceDto>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException("\"choices\" must be an array.");

        var list = new List<ChoiceDto>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.String:
                    list.Add(new ChoiceDto { Text = reader.GetString() });
                    break;
                case JsonTokenType.StartObject:
                    var dto = JsonSerializer.Deserialize(ref reader, QuizJsonContext.Default.ChoiceDto);
                    list.Add(dto ?? new ChoiceDto());
                    break;
                default:
                    throw new JsonException("Each choice must be text or an object like { \"text\": \"...\", \"image\": \"...\", \"correct\": true }.");
            }
        }
        return list;
    }

    public override void Write(Utf8JsonWriter writer, List<ChoiceDto> value, JsonSerializerOptions options)
        => throw new NotSupportedException();
}

/// <summary>Accepts "path", { "image": "path", "caption": "..." }, or a list of those (mixed is fine).</summary>
public sealed class PictureListConverter : JsonConverter<List<PictureDto>>
{
    private const string Shape = "A picture must be a path like \"images/x.jpg\", an object like { \"image\": \"images/x.jpg\", \"caption\": \"...\" }, or a list of those.";

    public override List<PictureDto>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartArray) return [ReadOne(ref reader)];

        var list = new List<PictureDto>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            list.Add(ReadOne(ref reader));
        return list;
    }

    private static PictureDto ReadOne(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String => new PictureDto { Image = reader.GetString() },
        JsonTokenType.StartObject => JsonSerializer.Deserialize(ref reader, QuizJsonContext.Default.PictureDto) ?? new PictureDto(),
        _ => throw new JsonException(Shape),
    };

    public override void Write(Utf8JsonWriter writer, List<PictureDto> value, JsonSerializerOptions options)
        => throw new NotSupportedException();
}

/// <summary>Source-generated serializer context: trim- and AOT-safe, no reflection.</summary>
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(QuizSetDto))]
[JsonSerializable(typeof(ChoiceDto))]
[JsonSerializable(typeof(PictureDto))]
public sealed partial class QuizJsonContext : JsonSerializerContext
{
}
