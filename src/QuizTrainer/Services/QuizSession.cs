using QuizTrainer.Models;

namespace QuizTrainer.Services;

public enum StudyMode
{
    /// <summary>Flip cards and grade yourself.</summary>
    Flashcards,
    /// <summary>Multiple choice with instant feedback.</summary>
    Practice,
    /// <summary>Multiple choice, results only at the end.</summary>
    Quiz
}

public enum Outcome { Pending, Correct, Wrong, TimedOut, Skipped }

public sealed class SessionOptions
{
    public StudyMode Mode { get; set; } = StudyMode.Practice;
    /// <summary>Null = every eligible question.</summary>
    public int? QuestionCount { get; set; }
    public bool ShuffleQuestions { get; set; } = true;
    public bool ShuffleChoices { get; set; } = true;
    public bool UseTimer { get; set; }
    /// <summary>Empty = all categories.</summary>
    public HashSet<string> Categories { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public SessionOptions Clone() => new()
    {
        Mode = Mode,
        QuestionCount = QuestionCount,
        ShuffleQuestions = ShuffleQuestions,
        ShuffleChoices = ShuffleChoices,
        UseTimer = UseTimer,
        Categories = new HashSet<string>(Categories, StringComparer.OrdinalIgnoreCase),
    };
}

public sealed class SessionItem
{
    internal SessionItem(Question question, IReadOnlyList<int> order)
    {
        Question = question;
        Order = order;
    }

    public Question Question { get; }

    /// <summary>Display position -> index into Question.Choices.</summary>
    public IReadOnlyList<int> Order { get; }

    public Outcome Outcome { get; internal set; } = Outcome.Pending;

    /// <summary>Original choice indexes the user picked (multiple choice only).</summary>
    public IReadOnlyList<int> Selected { get; internal set; } = [];

    public TimeSpan TimeSpent { get; internal set; }
    public bool IsAnswered => Outcome != Outcome.Pending;
}

public sealed record CategoryScore(string Category, int Correct, int Total);

public sealed record SessionSummary(
    int Total, int Correct, int Wrong, int TimedOut, int Skipped,
    double Percent, TimeSpan TimeSpent, bool? Passed, IReadOnlyList<CategoryScore> Categories);

/// <summary>
/// The state machine behind one run through a set. It knows nothing about the UI or the clock:
/// callers pass in how long a question took. That keeps it deterministic and testable.
/// </summary>
public sealed class QuizSession
{
    private QuizSession(QuizSet set, SessionOptions options, IReadOnlyList<SessionItem> items)
    {
        Set = set;
        Options = options;
        Items = items;
    }

    public QuizSet Set { get; }
    public SessionOptions Options { get; }
    public IReadOnlyList<SessionItem> Items { get; }
    public int Index { get; private set; }
    public bool IsFinished { get; private set; }
    public SessionItem Current => Items[Math.Min(Index, Items.Count - 1)];

    public StudyMode Mode => Options.Mode;

    /// <summary>The timer in effect, or null when the set has none or the user switched it off.</summary>
    public TimerConfig? ActiveTimer => Options.UseTimer ? Set.Timer : null;

    public int? TotalTimeLimit => ActiveTimer is { Mode: TimerMode.Total } t ? t.Seconds : null;

    public int? QuestionTimeLimit(SessionItem item) =>
        ActiveTimer is { Mode: TimerMode.PerQuestion } t ? item.Question.TimeSeconds ?? t.Seconds : null;

    /// <summary>How many questions would be eligible for these options (ignoring the count limit).</summary>
    public static int CountEligible(QuizSet set, SessionOptions options) => Eligible(set, options).Count();

    private static IEnumerable<Question> Eligible(QuizSet set, SessionOptions options) =>
        set.Questions.Where(q =>
            (options.Mode == StudyMode.Flashcards || q.HasChoices) &&
            (options.Categories.Count == 0 || options.Categories.Contains(q.Category)));

    public static QuizSession Create(QuizSet set, SessionOptions options, Random? rng = null, IEnumerable<Question>? only = null)
    {
        rng ??= Random.Shared;
        var pool = (only ?? Eligible(set, options)).ToList();
        if (pool.Count == 0)
            throw new InvalidOperationException("No questions match the selected options.");

        if (options.ShuffleQuestions) Shuffle(pool, rng);
        if (options.QuestionCount is > 0 && options.QuestionCount < pool.Count)
            pool = pool.Take(options.QuestionCount.Value).ToList();

        var items = pool.Select(q =>
        {
            var order = Enumerable.Range(0, q.Choices.Count).ToList();
            if (options.ShuffleChoices && !q.FixedOrder) Shuffle(order, rng);
            return new SessionItem(q, order);
        }).ToList();

        return new QuizSession(set, options, items);
    }

    /// <summary>A new session containing only the questions that were not answered correctly.</summary>
    public QuizSession? CreateRetryOfMissed(Random? rng = null)
    {
        var missed = Items.Where(i => i.Outcome != Outcome.Correct).Select(i => i.Question).ToList();
        if (missed.Count == 0) return null;
        var opts = Options.Clone();
        opts.QuestionCount = null;
        return Create(Set, opts, rng, missed);
    }

    // -------------------------------------------------------------- answers

    /// <summary>Grades a multiple choice answer. <paramref name="selected"/> are original choice indexes.</summary>
    public Outcome AnswerChoices(IEnumerable<int> selected, TimeSpan spent)
    {
        var item = RequireOpenItem();
        var picks = selected.Distinct().OrderBy(i => i).ToList();
        if (picks.Any(i => i < 0 || i >= item.Question.Choices.Count))
            throw new ArgumentOutOfRangeException(nameof(selected), "Choice index out of range.");

        var correct = item.Question.Choices
            .Select((c, i) => (c, i)).Where(x => x.c.IsCorrect).Select(x => x.i).OrderBy(i => i).ToList();

        item.Selected = picks;
        item.TimeSpent = spent;
        item.Outcome = picks.SequenceEqual(correct) ? Outcome.Correct : Outcome.Wrong;
        return item.Outcome;
    }

    public void AnswerFlashcard(bool knewIt, TimeSpan spent)
    {
        var item = RequireOpenItem();
        item.TimeSpent = spent;
        item.Outcome = knewIt ? Outcome.Correct : Outcome.Wrong;
    }

    public void TimeOut(TimeSpan spent) => Close(Outcome.TimedOut, spent);

    public void Skip(TimeSpan spent) => Close(Outcome.Skipped, spent);

    private void Close(Outcome outcome, TimeSpan spent)
    {
        var item = RequireOpenItem();
        item.TimeSpent = spent;
        item.Outcome = outcome;
    }

    /// <summary>Moves on. Returns false (and finishes the session) after the last question.</summary>
    public bool Next()
    {
        if (IsFinished) return false;
        if (!Current.IsAnswered) throw new InvalidOperationException("Answer or skip the current question first.");
        if (Index + 1 >= Items.Count)
        {
            IsFinished = true;
            return false;
        }
        Index++;
        return true;
    }

    /// <summary>
    /// Ends the session early. Open questions become TimedOut (the total timer ran out) or Skipped (the user quit).
    /// </summary>
    public void Finish(bool timeRanOut)
    {
        foreach (var item in Items.Where(i => !i.IsAnswered))
            item.Outcome = timeRanOut ? Outcome.TimedOut : Outcome.Skipped;
        IsFinished = true;
    }

    public SessionSummary Summarize()
    {
        var total = Items.Count;
        var correct = Items.Count(i => i.Outcome == Outcome.Correct);
        var percent = total == 0 ? 0 : Math.Round(100.0 * correct / total, 1);

        var categories = Items
            .GroupBy(i => i.Question.Category, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CategoryScore(g.Key, g.Count(i => i.Outcome == Outcome.Correct), g.Count()))
            .OrderBy(c => c.Category, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new SessionSummary(
            total,
            correct,
            Items.Count(i => i.Outcome == Outcome.Wrong),
            Items.Count(i => i.Outcome == Outcome.TimedOut),
            Items.Count(i => i.Outcome == Outcome.Skipped),
            percent,
            TimeSpan.FromTicks(Items.Sum(i => i.TimeSpent.Ticks)),
            Set.PassPercent is { } pass ? percent >= pass : null,
            categories);
    }

    private SessionItem RequireOpenItem()
    {
        if (IsFinished) throw new InvalidOperationException("The session is finished.");
        if (Current.IsAnswered) throw new InvalidOperationException("This question has already been answered.");
        return Current;
    }

    internal static void Shuffle<T>(IList<T> list, Random rng)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
