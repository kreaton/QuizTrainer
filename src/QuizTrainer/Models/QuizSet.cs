namespace QuizTrainer.Models;

public enum TimerMode
{
    /// <summary>Every question gets its own countdown.</summary>
    PerQuestion,
    /// <summary>One countdown for the whole session.</summary>
    Total
}

public sealed record TimerConfig(TimerMode Mode, int Seconds);

/// <summary>A picture ready to show: a data: URL, with an optional caption under it.</summary>
public sealed record Picture(string Url, string? Caption = null);

public sealed record Choice(string? Text, string? ImageUrl, bool IsCorrect);

public sealed class Question
{
    /// <summary>1-based position in the source file (used in messages).</summary>
    public required int Number { get; init; }
    public required string Text { get; init; }
    public string? Code { get; init; }
    /// <summary>Pictures shown with the question, in the written order.</summary>
    public IReadOnlyList<Picture> Images { get; init; } = [];
    public string? ImageUrl => Images.Count > 0 ? Images[0].Url : null;

    /// <summary>Empty for flash-card-only questions.</summary>
    public IReadOnlyList<Choice> Choices { get; init; } = [];

    /// <summary>What the back of a flash card / the feedback panel shows.</summary>
    public required string AnswerText { get; init; }
    /// <summary>Pictures shown with the answer.</summary>
    public IReadOnlyList<Picture> AnswerImages { get; init; } = [];
    public string? AnswerImageUrl => AnswerImages.Count > 0 ? AnswerImages[0].Url : null;
    public string? Explanation { get; init; }
    public required string Category { get; init; }

    /// <summary>Per-question override of the per-question timer.</summary>
    public int? TimeSeconds { get; init; }

    /// <summary>When true the choices keep the order written in the file.</summary>
    public bool FixedOrder { get; init; }

    public bool HasChoices => Choices.Count > 0;
    public int CorrectCount => Choices.Count(c => c.IsCorrect);
    public bool IsMultiAnswer => CorrectCount > 1;
}

public sealed class QuizSet
{
    public required string Title { get; init; }
    public string? Description { get; init; }
    public string? Author { get; init; }
    public string? Version { get; init; }
    public TimerConfig? Timer { get; init; }
    public bool ShuffleQuestions { get; init; } = true;
    public bool ShuffleChoices { get; init; } = true;
    public int? PassPercent { get; init; }
    public required IReadOnlyList<Question> Questions { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<string> Categories =>
        Questions.Select(q => q.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();

    public int ChoiceQuestionCount => Questions.Count(q => q.HasChoices);
}

public sealed class LoadResult
{
    public QuizSet? Set { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public bool Success => Set is not null && Errors.Count == 0;
}
