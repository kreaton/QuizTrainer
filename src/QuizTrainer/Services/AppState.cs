using QuizTrainer.Models;

namespace QuizTrainer.Services;

/// <summary>Holds the loaded set and the running session while the user moves between pages.</summary>
public sealed class AppState
{
    public QuizSet? Set { get; private set; }
    public IReadOnlyList<string> LoadWarnings { get; private set; } = [];
    public string? SourceName { get; private set; }
    public SessionOptions Options { get; set; } = new();
    public QuizSession? Session { get; set; }

    public void SetLoaded(QuizSet set, string sourceName)
    {
        Set = set;
        SourceName = sourceName;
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
