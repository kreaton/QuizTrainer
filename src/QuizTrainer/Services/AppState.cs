using QuizTrainer.Models;

namespace QuizTrainer.Services;

/// <summary>Holds the loaded set and the running session while the user moves between pages.</summary>
public sealed class AppState
{
    public QuizSet? Set { get; private set; }
    public IReadOnlyList<string> LoadWarnings { get; private set; } = [];
    public string? SourceName { get; private set; }
    /// <summary>Where the set was downloaded from; null for a file from the user's own device.</summary>
    public Uri? SourceUrl { get; private set; }
    /// <summary>The sample list, read once from samples/samples.json; null until then.</summary>
    public IReadOnlyList<Sample>? Samples { get; set; }
    public SessionOptions Options { get; set; } = new();
    public QuizSession? Session { get; set; }

    public void SetLoaded(QuizSet set, string sourceName, Uri? sourceUrl = null)
    {
        Set = set;
        SourceName = sourceName;
        SourceUrl = sourceUrl;
        LoadWarnings = set.Warnings;
        Session = null;
        Options = new SessionOptions
        {
            Mode = set.ChoiceQuestionCount > 0 ? StudyMode.Practice : StudyMode.Flashcards,
            ShuffleQuestions = set.ShuffleQuestions,
            ShuffleChoices = set.ShuffleChoices,
            UseTimer = set.Timer is not null,
        };
    }
}
