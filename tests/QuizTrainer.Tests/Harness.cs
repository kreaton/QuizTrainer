using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using QuizTrainer.Models;
using QuizTrainer.Pages;
using QuizTrainer.Services;

namespace QuizTrainer.Tests;

public static class Harness
{
    static int _pass, _fail;
    static readonly string RepoRoot = FindRepoRoot();
    static readonly string Samples = Path.Combine(RepoRoot, "src", "QuizTrainer", "wwwroot", "samples");

    static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "QuizTrainer", "wwwroot", "samples"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Run from inside the repository: could not find src/QuizTrainer/wwwroot/samples.");
    }

    static void Check(bool ok, string what)
    {
        if (ok) { _pass++; return; }
        _fail++;
        Console.WriteLine("  FAIL: " + what);
    }

    static void Section(string name) => Console.WriteLine($"== {name}");

    public static async Task<int> Main(string[] args)
    {
        if (args.Contains("snap")) { await Snap(); return 0; }
        LoaderTests();
        PictureTests();
        TextTests();
        SampleListTests();
        SessionTests();
        await ComponentTests();
        Console.WriteLine($"\n{_pass} checks passed, {_fail} failed");
        return _fail == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ helpers
    static byte[] Zip(params (string name, byte[] data)[] files)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (name, data) in files)
            {
                var e = z.CreateEntry(name);
                using var s = e.Open();
                s.Write(data);
            }
        return ms.ToArray();
    }
    static byte[] U(string s) => Encoding.UTF8.GetBytes(s);
    static LoadResult LoadSample(string name) => QuizSetLoader.Load(File.ReadAllBytes($"{Samples}/{name}"), name);
    static bool HasMsg(IEnumerable<string> msgs, string part) => msgs.Any(m => m.Contains(part, StringComparison.OrdinalIgnoreCase));

    const string TinyJson = """{ "title":"T", "questions":[ {"question":"Q?","choices":["a","b"],"answer":"a"} ] }""";

    // ------------------------------------------------------------------ loader
    static void LoaderTests()
    {
        Section("Loader: samples");
        var gof = LoadSample("gof-patterns.zip");
        Check(gof.Success, "gof loads: " + string.Join("; ", gof.Errors));
        var g = gof.Set!;
        Check(g.Title == "GoF Design Patterns", "gof title");
        Check(g.Questions.Count == 28, $"gof count {g.Questions.Count}");
        Check(g.Timer is { Mode: TimerMode.PerQuestion, Seconds: 45 }, "gof timer");
        Check(g.PassPercent == 75, "gof pass");
        Check(gof.Warnings.Count == 0, "gof warnings: " + string.Join("; ", gof.Warnings));
        Check(g.Questions.Count(q => q.ImageUrl?.StartsWith("data:image/svg+xml;base64,") == true) == 3, "gof 3 question images");
        Check(g.Questions.Count(q => q.AnswerImageUrl is not null) == 1, "gof 1 answer image");
        Check(g.Questions.Count(q => !q.HasChoices) == 5, $"gof flashcard-only {g.Questions.Count(q => !q.HasChoices)}");
        Check(g.Questions.Count(q => q.IsMultiAnswer) == 2, $"gof multi-answer {g.Questions.Count(q => q.IsMultiAnswer)}");
        Check(g.Questions.Single(q => q.Text.StartsWith("Which pattern does this fluent")).TimeSeconds == 60, "timeSeconds override");
        Check(g.Questions.Single(q => q.Text.StartsWith("Which pattern does this fluent")).Code!.Contains("PizzaBuilder"), "code snippet kept");
        Check(g.Categories.SequenceEqual(["Basics", "Behavioral", "Creational", "Structural"]), "gof categories: " + string.Join(",", g.Categories));
        Check(g.Questions.Where(q => q.HasChoices && !q.IsMultiAnswer).All(q => q.CorrectCount == 1), "single questions have exactly one correct");
        var notCat = g.Questions.Single(q => q.Text.Contains("NOT one of the three"));
        Check(notCat.FixedOrder && notCat.Choices.Single(c => c.IsCorrect).Text == "Architectural", "fixedOrder + answer matching");
        var single = g.Questions.First(q => q.Text.Contains("only one instance"));
        Check(single.AnswerText == "Singleton", "derived answer text");

        var lotr = LoadSample("lotr.zip");
        Check(lotr.Success, "lotr loads: " + string.Join("; ", lotr.Errors));
        var l = lotr.Set!;
        Check(l.Questions.Count == 25, "lotr count");
        Check(l.Timer is { Mode: TimerMode.Total, Seconds: 900 }, "lotr timer");
        Check(l.Questions.Any(q => q.Choices.Any(c => c.Text == "Andúril" && c.IsCorrect)), "diacritics preserved and matched");
        Check(l.Questions.Count(q => q.ImageUrl is not null) == 1, "lotr route image");
        Check(lotr.Warnings.Count == 0, "lotr warnings: " + string.Join("; ", lotr.Warnings));

        var trees = LoadSample("danske-traeer-og-buske.zip");
        Check(trees.Success && trees.Warnings.Count == 0, "trees load: " + string.Join("; ", trees.Errors.Concat(trees.Warnings)));
        Check(trees.Set!.Questions.Count == 143 && trees.Set.Questions.Count(q => q.ImageUrl is not null) == 133 && trees.Set.Questions.Count(q => q.Images.Count > 1 && q.Images.All(p => p.Caption is not null)) == 16, "trees question and picture count");

        foreach (var (file, count) in new[] { ("synnejysk-sproch.zip", 100), ("nordisk-mytologi.zip", 100), ("europe_2026_quiz.json", 25) })
        {
            var set = LoadSample(file);
            Check(set.Success && set.Warnings.Count == 0 && set.Set!.Questions.Count == count && set.Set.Questions.All(q => q.HasChoices && q.CorrectCount == 1),
                $"{file} loads: " + string.Join("; ", set.Errors.Concat(set.Warnings)));
        }

        foreach (var (file, pictures) in new[] { ("harry-potter.zip", 55), ("disney-film.zip", 56) })
        {
            var set = LoadSample(file);
            Check(set.Success && set.Warnings.Count == 0 && set.Set!.Questions.Count == 100 && set.Set.Questions.All(q => q.HasChoices && q.CorrectCount == 1)
                && set.Set.Questions.Count(q => q.ImageUrl is not null || q.AnswerImageUrl is not null) == pictures,
                $"{file} loads: " + string.Join("; ", set.Errors.Concat(set.Warnings)));
        }

        foreach (var (file, count, pictures) in new[] { ("Scientists1740-1940.zip", 50, 51), ("famous-painters-1860-1960.zip", 80, 0) })
        {
            var set = QuizSetLoader.Load(File.ReadAllBytes(Path.Combine(RepoRoot, "quizzes", file)), file);
            Check(set.Success && set.Warnings.Count == 0 && set.Set!.Questions.Count == count && (pictures == 0 || set.Set.Questions.Sum(q => q.Images.Count) == pictures),
                $"quizzes/{file} loads: " + string.Join("; ", set.Errors.Concat(set.Warnings)) + $" ({set.Set?.Questions.Sum(q => q.Images.Count)} pictures)");
        }

        var fly = LoadSample("danske-dagsommerfugle.zip");
        Check(fly.Success, "butterflies load: " + string.Join("; ", fly.Errors));
        Check(fly.Set!.Questions.Count == 99, $"butterflies count {fly.Set!.Questions.Count}");
        Check(fly.Set!.Questions.All(q => q.ImageUrl is not null && q.AnswerImageUrl is not null), "every butterfly has both pictures");
        Check(fly.Set!.Questions.All(q => q.HasChoices && q.CorrectCount == 1), "every butterfly has one correct choice");
        Check(fly.Warnings.Count == 0, "butterfly warnings: " + string.Join("; ", fly.Warnings));

        Section("Loader: zip layouts");
        var png = new byte[] { 1, 2, 3 };
        var json = """{"title":"X","questions":[{"question":"Q","image":"images/a.png","answer":"A"}]}""";
        var wrapped = QuizSetLoader.Load(Zip(("my-set\\quiz.json", U(json)), ("my-set\\images\\a.png", png)), "w.zip");
        Check(wrapped.Success && wrapped.Set!.Questions[0].ImageUrl == "data:image/png;base64,AQID", "wrapper folder + backslash entry names");
        var macos = QuizSetLoader.Load(Zip(("__MACOSX/._quiz.json", U("garbage")), ("quiz.json", U(json)), ("images/a.png", png), (".DS_Store", U("x"))), "m.zip");
        Check(macos.Success && macos.Warnings.Count == 0, "macOS junk ignored: " + string.Join(";", macos.Errors));
        var ci = QuizSetLoader.Load(Zip(("quiz.json", U(json)), ("Images/A.PNG", png)), "ci.zip");
        Check(ci.Success && ci.Set!.Questions[0].ImageUrl is not null, "case-insensitive image path");
        var rootRel = QuizSetLoader.Load(Zip(("sub/quiz.json", U(json)), ("images/a.png", png)), "r.zip");
        Check(rootRel.Success && rootRel.Set!.Questions[0].ImageUrl is not null, "image relative to zip root as fallback");
        var named = QuizSetLoader.Load(Zip(("other.json", U(TinyJson)), ("quiz.json", U(TinyJson))), "n.zip");
        Check(named.Success, "prefers quiz.json among several");
        var many = QuizSetLoader.Load(Zip(("a.json", U(TinyJson)), ("b.json", U(TinyJson))), "n.zip");
        Check(!many.Success && HasMsg(many.Errors, "several .json"), "ambiguous json");
        var none = QuizSetLoader.Load(Zip(("readme.txt", U("hi"))), "n.zip");
        Check(!none.Success && HasMsg(none.Errors, "No .json"), "no json");
        var corrupt = QuizSetLoader.Load([0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4, 5, 6, 7, 8], "c.zip");
        Check(!corrupt.Success && HasMsg(corrupt.Errors, "zip"), "corrupt zip: " + string.Join(";", corrupt.Errors));
        var traversal = QuizSetLoader.Load(Zip(("quiz.json", U(json)), ("../../images/a.png", png)), "t.zip");
        Check(traversal.Success, "path traversal entry is normalised, not followed");

        Section("Loader: bare json and encodings");
        var bare = QuizSetLoader.Load(U(TinyJson), "t.json");
        Check(bare.Success, "bare json");
        var bom = QuizSetLoader.Load([0xEF, 0xBB, 0xBF, .. U(TinyJson)], "t.json");
        Check(bom.Success, "utf-8 BOM");
        var utf16 = QuizSetLoader.Load([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(TinyJson)], "t.json");
        Check(utf16.Success, "utf-16 LE (PowerShell) file");
        var comments = QuizSetLoader.Load(U("""
            { // comment
              "Title": "C", /* block */
              "questions": [ { "question": "Q", "answer": "A", }, ],
            }
            """), "c.json");
        Check(comments.Success && comments.Set!.Title == "C", "comments, trailing commas, case-insensitive names: " + string.Join(";", comments.Errors));
        var imgInBare = QuizSetLoader.Load(U("""{"title":"B","questions":[{"question":"Q","answer":"A","image":"x.png"}]}"""), "b.json");
        Check(imgInBare.Success && HasMsg(imgInBare.Warnings, "bare .json"), "bare json with image → warning");

        Section("Loader: validation errors");
        LoadResult L(string j) => QuizSetLoader.Load(U(j), "t.json");
        var bad = L("{ \"title\": \"x\", \"questions\": [ ");
        Check(!bad.Success && HasMsg(bad.Errors, "not valid"), "syntax error: " + string.Join(";", bad.Errors));
        Console.WriteLine("    e.g. " + bad.Errors.FirstOrDefault());
        var r = L("""{"title":"x","questions":[]}""");
        Check(!r.Success && HasMsg(r.Errors, "no questions"), "empty questions");
        r = L("""{"title":"x","questions":[{"answer":"a"}]}""");
        Check(!r.Success && HasMsg(r.Errors, "Question 1") && HasMsg(r.Errors, "\"question\" is missing"), "missing question text");
        r = L("""{"title":"x","questions":[{"question":"Q","choices":["a","b"],"answer":"c"}]}""");
        Check(!r.Success && HasMsg(r.Errors, "does not match any choice"), "answer mismatch: " + string.Join(";", r.Errors));
        r = L("""{"title":"x","questions":[{"question":"Q","choices":["a","b"]}]}""");
        Check(!r.Success && HasMsg(r.Errors, "no correct choice"), "no correct choice");
        r = L("""{"title":"x","questions":[{"question":"Q","choices":["a"],"answer":"a"}]}""");
        Check(!r.Success && HasMsg(r.Errors, "at least two"), "single choice");
        r = L("""{"title":"x","questions":[{"question":"Q"}]}""");
        Check(!r.Success && HasMsg(r.Errors, "needs an \"answer\""), "flashcard without answer");
        r = L("""{"title":"x","timer":{"mode":"sometimes","seconds":5},"questions":[{"question":"Q","answer":"A"}]}""");
        Check(!r.Success && HasMsg(r.Errors, "timer.mode"), "bad timer mode");
        r = L("""{"title":"x","timer":{"seconds":0},"questions":[{"question":"Q","answer":"A"}]}""");
        Check(!r.Success && HasMsg(r.Errors, "timer.seconds"), "bad timer seconds");
        r = L("""{"title":"x","timer":{"seconds":20},"questions":[{"question":"Q","answer":"A"}]}""");
        Check(r.Success && r.Set!.Timer is { Mode: TimerMode.PerQuestion, Seconds: 20 }, "timer mode defaults to perQuestion");
        r = L("""{"title":"x","timer":{"mode":"per-question","seconds":20},"questions":[{"question":"Q","answer":"A"}]}""");
        Check(r.Success && r.Set!.Timer!.Mode == TimerMode.PerQuestion, "per-question spelling accepted");
        r = L("""{"title":"x","questions":[{"question":"Q","answer":"A","timeSeconds":9}]}""");
        Check(r.Success && r.Set!.Questions[0].TimeSeconds is null && HasMsg(r.Warnings, "timeSeconds"), "timeSeconds ignored without timer (warning)");
        r = L("""{"questions":[{"question":"Q","answer":"A"}]}""");
        Check(r.Success && r.Set!.Title == "t" && HasMsg(r.Warnings, "no \"title\""), "missing title falls back");
        r = L("""{"title":"x","questions":[{"question":"Q","choices":[{"text":"a","correct":true},{"text":"b","correct":true},{"text":"c"}]}]}""");
        Check(r.Success && r.Set!.Questions[0].IsMultiAnswer && r.Set.Questions[0].AnswerText == "a\nb", "flagged multi answer");
        r = L("""{"title":"x","questions":[{"question":"Q","choices":["a","b","c"],"answer":["a","c"]}]}""");
        Check(r.Success && r.Set!.Questions[0].CorrectCount == 2, "answer list matches several choices");
        r = L("""{"title":"x","questions":[{"question":"Q","choices":[{"text":"a","correct":true},"b"],"answer":"free text back"}]}""");
        Check(r.Success && r.Set!.Questions[0].AnswerText == "free text back", "flagged correct + free-text answer");
        r = L("""{"title":"x","questions":[{"question":"Q","choices":[ {"image":"missing.png","correct":true},"b"]}]}""");
        Check(!r.Success && HasMsg(r.Errors, "no text and no usable image"), "image-only choice with missing image is an error");
        r = QuizSetLoader.Load(Zip(("quiz.json", U("""{"title":"x","questions":[{"question":"Q","answer":"A","image":"https://example.com/x.png"}]}"""))), "e.zip");
        Check(r.Success && HasMsg(r.Warnings, "external image") && r.Set!.Questions[0].ImageUrl is null, "external image URL refused");
        r = L("""{"title":"x","questions":[{"question":"Q","answer":5}]}""");
        Check(!r.Success, "wrong JSON type is reported: " + string.Join(";", r.Errors));
        Console.WriteLine("    e.g. " + r.Errors.FirstOrDefault());
        r = L("""{"title":"x","questions":[{"question":"Q","choices":[1,2],"answer":"1"}]}""");
        Check(!r.Success, "numeric choices rejected with message: " + string.Join(";", r.Errors));

        Section("Loader: limits");
        var bigImage = QuizSetLoader.Load(Zip(("quiz.json", U(json)), ("images/a.png", new byte[11 * 1024 * 1024])), "big.zip");
        Check(bigImage.Success && HasMsg(bigImage.Warnings, "larger than") && bigImage.Set!.Questions[0].ImageUrl is null, "oversized image skipped with warning");
        var manyErrors = L("{\"title\":\"x\",\"questions\":[" + string.Join(",", Enumerable.Repeat("{\"answer\":\"a\"}", 100)) + "]}");
        Check(!manyErrors.Success && manyErrors.Errors.Count <= 41 && HasMsg(manyErrors.Errors, "more."), "error list is capped");
    }


    // -------------------------------------------------------------- snapshots
    static string Page(string body) => """
        <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1.0">
        <meta name="color-scheme" content="light dark"><link rel="stylesheet" href="app.css"></head><body>
        <div class="shell"><header class="topbar"><a class="brand active" href="#"><span class="brand-mark">Q</span> Quiz Trainer</a>
        <nav><a class="active" href="#">Home</a><a href="#">File format</a></nav></header>
        <main class="content">
        """ + body + """
        </main><footer class="footer">Runs entirely in your browser. Your question files are never uploaded anywhere.</footer></div></body></html>
        """;

    static async Task Snap()
    {
        var dir = Path.Combine(Path.GetTempPath(), "quiztrainer-snap"); Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(RepoRoot, "src", "QuizTrainer", "wwwroot", "css", "app.css"), $"{dir}/app.css", true);
        void Save(string name, TestRenderer r, int id) => File.WriteAllText($"{dir}/{name}.html", Page(r.Dom(id).ToHtml()));

        var gof = SampleSet();
        var (r1, st1, _) = Setup();
        var id = await r1.RenderAsync<Home>();
        Save("home-empty", r1, id);
        await r1.Click(id, b => b.Text == "GoF design patterns");
        Save("home-loaded", r1, id);

        QuizSession One(string contains, StudyMode mode, bool timer = true)
        {
            var q = gof.Questions.First(x => x.Text.Contains(contains) || (x.Code?.Contains(contains) ?? false));
            return QuizSession.Create(gof, new SessionOptions { Mode = mode, UseTimer = timer, ShuffleChoices = false }, new Random(3), only: [q]);
        }

        var (r2, st2, _) = Setup();
        st2.SetLoaded(gof, "g"); st2.Session = One("class diagram show", StudyMode.Practice);
        // first match is the Decorator diagram question
        var p = await r2.RenderAsync<Play>();
        Save("play-question", r2, p);
        var s2 = st2.Session; var ci = s2.Current.Question.Choices.ToList().FindIndex(c => !c.IsCorrect);
        await r2.Click(p, b => b.Class.Contains("choice") && b.Text.EndsWith(s2.Current.Question.Choices[ci].Text!));
        Save("play-feedback-wrong", r2, p);

        var (r3, st3, _) = Setup();
        st3.SetLoaded(gof, "g"); st3.Session = One("select all that apply", StudyMode.Practice, timer: false);
        var p3 = await r3.RenderAsync<Play>();
        await r3.Click(p3, b => b.Class.Contains("choice") && b.Text.Contains("Loading a large image"));
        Save("play-multi", r3, p3);

        var (r4, st4, _) = Setup();
        st4.SetLoaded(gof, "g"); st4.Session = One("three members", StudyMode.Flashcards, timer: false);
        var p4 = await r4.RenderAsync<Play>();
        await r4.Click(p4, b => b.Text == "Show answer");
        Save("play-flashcard-back", r4, p4);

        var (r5, st5, _) = Setup();
        st5.SetLoaded(gof, "g"); st5.Session = One("fluent construction", StudyMode.Practice);
        var p5 = await r5.RenderAsync<Play>();
        Save("play-code", r5, p5);

        // results from a mixed session
        var (r6, st6, _) = Setup();
        st6.SetLoaded(gof, "g");
        var sess = QuizSession.Create(gof, new SessionOptions { Mode = StudyMode.Practice, QuestionCount = 10, UseTimer = true }, new Random(5));
        var rnd = new Random(9);
        while (!sess.IsFinished)
        {
            var q = sess.Current.Question;
            var correct = q.Choices.Select((c, i) => (c, i)).Where(x => x.c.IsCorrect).Select(x => x.i).ToList();
            var roll = rnd.Next(10);
            if (roll < 6) sess.AnswerChoices(correct, TimeSpan.FromSeconds(rnd.Next(5, 30)));
            else if (roll < 8) sess.AnswerChoices([q.Choices.ToList().FindIndex(c => !c.IsCorrect)], TimeSpan.FromSeconds(12));
            else if (roll < 9) sess.TimeOut(TimeSpan.FromSeconds(45));
            else sess.Skip(TimeSpan.FromSeconds(3));
            sess.Next();
        }
        st6.Session = sess;
        var p6 = await r6.RenderAsync<Results>();
        Save("results", r6, p6);

        var (r7, st7, _) = Setup();
        var p7 = await r7.RenderAsync<Format>();
        Save("format", r7, p7);
        Console.WriteLine("snapshots written to " + dir);
    }

    // ----------------------------------------------------------------- session
    static QuizSet SampleSet(string name = "gof-patterns.zip") => LoadSample(name).Set!;

    static void SessionTests()
    {
        Section("Session");
        var set = SampleSet();
        var rng = new Random(42);

        var practice = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice }, rng);
        Check(practice.Items.Count == 23, $"practice excludes flash-card-only ({practice.Items.Count})");
        var flash = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Flashcards }, rng);
        Check(flash.Items.Count == 28, "flashcards include everything");

        var shuffled = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, ShuffleQuestions = true }, new Random(1));
        var ordered = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, ShuffleQuestions = false, ShuffleChoices = false }, new Random(1));
        Check(!shuffled.Items.Select(i => i.Question.Number).SequenceEqual(ordered.Items.Select(i => i.Question.Number)), "questions get shuffled");
        Check(ordered.Items.Select(i => i.Question.Number).SequenceEqual(ordered.Items.Select(i => i.Question.Number).OrderBy(x => x)), "no shuffle keeps file order");
        Check(ordered.Items.All(i => i.Order.SequenceEqual(Enumerable.Range(0, i.Question.Choices.Count))), "no choice shuffle keeps order");
        Check(shuffled.Items.All(i => i.Order.OrderBy(x => x).SequenceEqual(Enumerable.Range(0, i.Question.Choices.Count))), "choice order is a permutation");
        Check(shuffled.Items.Any(i => !i.Order.SequenceEqual(Enumerable.Range(0, i.Question.Choices.Count))), "choices actually get shuffled");
        Check(shuffled.Items.Where(i => i.Question.FixedOrder).All(i => i.Order.SequenceEqual(Enumerable.Range(0, i.Question.Choices.Count))), "fixedOrder respected under shuffle");

        var limited = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, QuestionCount = 5 }, rng);
        Check(limited.Items.Count == 5, "question count limit");
        var cat = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Flashcards, Categories = new(StringComparer.OrdinalIgnoreCase) { "creational" } }, rng);
        Check(cat.Items.Count == 6 && cat.Items.All(i => i.Question.Category == "Creational"), $"category filter case-insensitive ({cat.Items.Count})");
        Check(QuizSession.CountEligible(set, new SessionOptions { Mode = StudyMode.Practice, Categories = new() { "Nope" } }) == 0, "no match → 0");
        try { QuizSession.Create(set, new SessionOptions { Categories = new() { "Nope" } }); Check(false, "should throw"); }
        catch (InvalidOperationException) { Check(true, ""); }

        // grading
        var s = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, ShuffleQuestions = false, ShuffleChoices = false }, rng);
        var it = s.Current;
        int correctIdx = it.Question.Choices.ToList().FindIndex(c => c.IsCorrect);
        Check(s.AnswerChoices([correctIdx], TimeSpan.FromSeconds(3)) == Outcome.Correct, "correct single");
        Check(s.Next(), "next");
        var wrongIdx = s.Current.Question.Choices.ToList().FindIndex(c => !c.IsCorrect);
        Check(s.AnswerChoices([wrongIdx], TimeSpan.FromSeconds(1)) == Outcome.Wrong, "wrong single");
        try { s.AnswerChoices([0], TimeSpan.Zero); Check(false, "double answer should throw"); } catch (InvalidOperationException) { Check(true, ""); }

        // multi-answer exact match
        var proxy = set.Questions.Single(q => q.IsMultiAnswer && q.Text.Contains("Proxy"));
        var multi = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, ShuffleQuestions = false, ShuffleChoices = false }, rng, only: [proxy]);
        var correct = proxy.Choices.Select((c, i) => (c, i)).Where(x => x.c.IsCorrect).Select(x => x.i).ToList();
        Check(correct.Count == 3, "proxy has 3 correct");
        Check(multi.AnswerChoices(correct.Take(2), TimeSpan.Zero) == Outcome.Wrong, "partial multi = wrong");
        var multi2 = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice }, rng, only: [proxy]);
        Check(multi2.AnswerChoices(Enumerable.Reverse(correct), TimeSpan.Zero) == Outcome.Correct, "exact multi in any order = correct");
        var multi3 = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice }, rng, only: [proxy]);
        var extra = proxy.Choices.ToList().FindIndex(c => !c.IsCorrect);
        Check(multi3.AnswerChoices(correct.Append(extra), TimeSpan.Zero) == Outcome.Wrong, "all correct + one extra = wrong");

        // outcomes, summary, retry
        var t = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, QuestionCount = 6, ShuffleQuestions = false }, rng);
        void AnswerRight(QuizSession q) => q.AnswerChoices(q.Current.Question.Choices.Select((c, i) => (c, i)).Where(x => x.c.IsCorrect).Select(x => x.i), TimeSpan.FromSeconds(2));
        AnswerRight(t); t.Next();
        AnswerRight(t); t.Next();
        t.AnswerChoices([t.Current.Question.Choices.ToList().FindIndex(c => !c.IsCorrect)], TimeSpan.FromSeconds(2)); t.Next();
        t.TimeOut(TimeSpan.FromSeconds(45)); t.Next();
        t.Skip(TimeSpan.FromSeconds(1)); t.Next();
        try { t.Next(); Check(false, "Next on unanswered should throw"); } catch (InvalidOperationException) { Check(true, ""); }
        t.Finish(timeRanOut: true);
        var sum = t.Summarize();
        Check(t.IsFinished && sum is { Total: 6, Correct: 2, Wrong: 1, TimedOut: 2, Skipped: 1 }, $"summary counts {sum}");
        Check(Math.Abs(sum.Percent - 33.3) < 0.01, "percent " + sum.Percent);
        Check(sum.Passed == false, "pass/fail from passPercent");
        Check(sum.TimeSpent == TimeSpan.FromSeconds(2 + 2 + 2 + 45 + 1), "time sum " + sum.TimeSpent);
        Check(sum.Categories.Sum(c => c.Total) == 6 && sum.Categories.Sum(c => c.Correct) == 2, "category tallies");
        var retry = t.CreateRetryOfMissed(rng);
        Check(retry is not null && retry.Items.Count == 4 && retry.Items.All(i => i.Outcome == Outcome.Pending), "retry contains the 4 not-correct questions");
        var q2 = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, QuestionCount = 1 }, rng);
        AnswerRight(q2); q2.Next();
        Check(q2.IsFinished && q2.CreateRetryOfMissed() is null, "perfect run → nothing to retry");

        var quit = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, QuestionCount = 3 }, rng);
        quit.Finish(timeRanOut: false);
        Check(quit.Summarize().Skipped == 3, "quitting marks everything skipped");

        // timer helpers
        var timed = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, UseTimer = true }, rng);
        var longQ = timed.Items.FirstOrDefault(i => i.Question.TimeSeconds == 60);
        Check(timed.ActiveTimer is not null && timed.TotalTimeLimit is null, "perQuestion timer active");
        Check(longQ is not null && timed.QuestionTimeLimit(longQ) == 60, "per-question override");
        Check(timed.Items.Where(i => i != longQ).All(i => timed.QuestionTimeLimit(i) == 45), "default 45 s");
        var off = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, UseTimer = false }, rng);
        Check(off.ActiveTimer is null && off.QuestionTimeLimit(off.Current) is null && off.TotalTimeLimit is null, "timer can be switched off");
        var lotrSession = QuizSession.Create(SampleSet("lotr.zip"), new SessionOptions { Mode = StudyMode.Practice, UseTimer = true }, rng);
        Check(lotrSession.TotalTimeLimit == 900 && lotrSession.QuestionTimeLimit(lotrSession.Current) is null, "total timer");
    }

    // ------------------------------------------------------------------ pictures
    static void PictureTests()
    {
        Section("Several pictures per question");
        byte[] a = [1], b = [2], c = [3];
        LoadResult Load(string question, params (string, byte[])[] files) =>
            QuizSetLoader.Load(Zip([("quiz.json", U($$"""{"title":"P","questions":[{{question}}]}""")), .. files]), "p.zip");
        var imgs = new[] { ("images/a.png", a), ("images/b.png", b), ("images/c.png", c) };

        var one = Load("""{"question":"Q","image":"images/a.png","answer":"A"}""", imgs);
        Check(one.Success && one.Set!.Questions[0].Images is [{ Url: "data:image/png;base64,AQ==", Caption: null }], "a single path still works");

        var list = Load("""{"question":"Q","image":["images/a.png",{"image":"images/b.png","caption":" Bark "}],"images":"images/c.png","answer":"A"}""", imgs);
        var q = list.Set?.Questions[0];
        Check(list.Success && list.Warnings.Count == 0 && q!.Images.Count == 3 && q.Images[1].Caption == "Bark" && q.Images[2].Url.EndsWith("Aw=="),
            "a list, an object with a caption, and image + images together, in order: " + string.Join(";", list.Errors.Concat(list.Warnings)));

        var answer = Load("""{"question":"Q","answer":"A","answerImage":{"image":"images/a.png","caption":"Upper side"},"answerImages":["images/b.png"]}""", imgs);
        Check(answer.Success && answer.Set!.Questions[0].AnswerImages.Select(p => p.Caption).SequenceEqual(["Upper side", null]), "answer pictures with captions");

        var gaps = Load("""{"question":"Q","answer":"A","images":["images/a.png","images/missing.png",{"caption":"no path"}]}""", imgs);
        Check(gaps.Success && gaps.Set!.Questions[0].Images.Count == 1 && HasMsg(gaps.Warnings, "image 2") && HasMsg(gaps.Warnings, "missing.png") && HasMsg(gaps.Warnings, "without \"image\""),
            "unusable pictures are left out with a warning naming them: " + string.Join(" | ", gaps.Warnings));

        var tooMany = Load($$"""{"question":"Q","answer":"A","images":[{{string.Join(",", Enumerable.Repeat("\"images/a.png\"", 14))}}]}""", imgs);
        Check(tooMany.Success && tooMany.Set!.Questions[0].Images.Count == QuizSetLoader.MaxPicturesPerQuestion && HasMsg(tooMany.Warnings, "more than 12 pictures"), "at most 12 pictures");

        var bad = Load("""{"question":"Q","answer":"A","images":[42]}""");
        Check(!bad.Success && HasMsg(bad.Errors, "A picture must be a path"), "a number is not a picture: " + string.Join(";", bad.Errors));

        var bare = QuizSetLoader.Load(U("""{"questions":[{"question":"Q","answer":"A","images":["x.png","y.png"]}]}"""), "b.json");
        Check(bare.Success && bare.Set!.Questions[0].Images.Count == 0 && bare.Warnings.Count(w => w.Contains("bare .json")) == 2, "a bare .json ignores every picture");
    }

    // ------------------------------------------------------------- languages
    static void TextTests()
    {
        Section("Interface languages");
        Check(Texts.Languages.Select(l => l.Code).SequenceEqual(["en", "da"]) && Texts.Languages[1].Name == "Dansk", "English and Danish, English first: " + string.Join(",", Texts.Languages));
        var en = Texts.Keys("en").ToHashSet();
        foreach (var l in Texts.Languages.Skip(1))
        {
            var keys = Texts.Keys(l.Code).ToHashSet();
            Check(keys.SetEquals(en), $"{l.Code}.json has the same texts as en.json; missing: {string.Join(", ", en.Except(keys))}; extra: {string.Join(", ", keys.Except(en))}");
        }

        // every key the code asks for exists in en.json
        var src = Path.Combine(RepoRoot, "src", "QuizTrainer");
        var code = string.Join("\n", Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(p => (p.EndsWith(".razor") || p.EndsWith(".cs")) && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(File.ReadAllText));
        var used = System.Text.RegularExpressions.Regex.Matches(code, @"\b[Tt](?:\.(F|N|Html))?[\[(]\s*""([a-zA-Z]+\.[a-zA-Z.]+)""")
            .Select(m => (plural: m.Groups[1].Value == "N", key: m.Groups[2].Value)).Distinct().ToList();
        var keysInArrays = System.Text.RegularExpressions.Regex.Matches(code, @"""(format\.ref\.[a-zA-Z]+)""").Select(m => (plural: false, key: m.Groups[1].Value));
        var missing = used.Concat(keysInArrays).Where(u => u.plural ? !en.Contains(u.key + ".one") || !en.Contains(u.key + ".other") : !en.Contains(u.key)).Select(u => u.key).Distinct().ToList();
        Check(used.Count > 100 && missing.Count == 0, $"{used.Count} keys used, missing in en.json: {string.Join(", ", missing)}");

        var da = new Texts("da-DK");
        Check(da.Language == "da" && new Texts("fr").Language == "en" && new Texts(null).Language == "en", "language matching");
        Check(da.N("meta.questions", 1) == "1 spørgsmål" && Texts.English.N("meta.questions", 1) == "1 question" && Texts.English.N("meta.questions", 2) == "2 questions", "plural forms");
        Check(da["no.such.key"] == "no.such.key", "an unknown key shows itself");
        Check(Texts.English.Html("format.layout.share", "<b>").Value.Contains("&lt;b&gt;?zip="), "HTML texts encode their arguments");
        var changed = 0;
        da.Changed += () => changed++;
        da.Use("da"); da.Use("en"); da.Use("EN");
        Check(changed == 1 && da.Language == "en", "Changed fires only on a real change");

        var danish = QuizSetLoader.Load(U("""{"questions":[{"question":"Q","choices":["a","b"],"answer":"c"}]}"""), "d.json", new Texts("da"));
        Check(!danish.Success && HasMsg(danish.Errors, "passer ikke til nogen svarmulighed"), "loader messages in Danish: " + string.Join(";", danish.Errors));
    }

    static void SampleListTests()
    {
        Section("Sample list");
        var listUri = new Uri("https://kreaton.github.io/QuizTrainer/samples/samples.json");
        var problems = new List<string>();
        var list = SampleList.Parse("""
            { // comments are fine
              "samples": [
                { "name": "Local", "url": "a.zip" },
                { "name": "Up one", "url": "../other/b.zip" },
                { "name": "Remote", "url": "https://example.com/sets/c.zip" },
                { "name": "GitHub", "url": "https://github.com/o/r/blob/main/d.zip" },
                { "name": "No url" },
                { "name": "Bad", "url": "ftp://x/y.zip" },
              ]
            }
            """, listUri, problems);
        Check(list.Select(s => s.Url.AbsoluteUri).SequenceEqual([
            "https://kreaton.github.io/QuizTrainer/samples/a.zip",
            "https://kreaton.github.io/QuizTrainer/other/b.zip",
            "https://example.com/sets/c.zip",
            "https://raw.githubusercontent.com/o/r/main/d.zip"]) && problems.Count == 2,
            "relative to the list, remote, GitHub; bad entries skipped: " + string.Join(", ", list.Select(s => s.Url)) + " / " + string.Join("; ", problems));
        Check(SampleList.Parse("""[{"name":"A","url":"a.zip"}]""", listUri).Count == 1, "a bare array works too");
        Check(SampleList.Parse("{ nope", listUri, problems).Count == 0 && SampleList.Parse("""{"x":1}""", listUri).Count == 0, "broken lists give no samples");

        var shipped = SampleList.Parse(File.ReadAllText($"{Samples}/samples.json"), listUri);
        Check(shipped.Select(s => s.Name).SequenceEqual(["The Lord of the Rings", "Danske dagsommerfugle", "Danske træer og buske", "Æ synnejysk sproch", "Nordisk mytologi", "Harry Potter", "Disneyfilm fra de sidste 20 år", "Europe 2026"]), "the shipped list: " + string.Join("|", shipped.Select(s => s.Name)));
        Check(shipped.All(s => File.Exists(Path.Combine(Samples, s.Url.Segments[^1]))), "every shipped sample exists");
    }

    static async Task LanguageTests()
    {
        var texts = new Texts("da");
        var (r, state, _) = Setup(texts: texts);
        var id = await r.RenderAsync<Home>();
        Check(r.Dom(id).Text.Contains("Slip en .zip her") && r.Dom(id).Find("option").First().Text == "Vælg et eksempel…", "home page in Danish");
        await PickSample(r, id, "Danske træer og buske");
        Check(state.Set?.Title == "Danske træer og buske" && StartLabel(r, id).StartsWith("Start (") && r.Dom(id).Text.Contains("Vælg, hvordan du vil øve dig"), "Danish after loading");
        await r.Dispatcher.InvokeAsync(() => texts.Use("en"));
        Check(r.Dom(id).Text.Contains("Choose how to study") && !r.Dom(id).Text.Contains("Vælg, hvordan"), "switching language redraws the page");
    }

    static async Task EveryPageInEveryLanguage()
    {
        foreach (var l in Texts.Languages)
        {
            var (r, state, _) = Setup(texts: new Texts(l.Code));
            async Task Renders<TPage>(string what) where TPage : IComponent
            {
                var before = r.Errors.Count;
                var id = await r.RenderAsync<TPage>();
                var text = r.Dom(id).Text;
                Check(r.Errors.Count == before && text.Length > 20, $"{what} renders in {l.Code}: " + string.Join("; ", r.Errors.Skip(before).Select(e => e.Message)));
                // no key left untranslated: a key would show as words joined by dots, like "home.lead"
                var keys = System.Text.RegularExpressions.Regex.Matches(text, @"\b[a-z]+\.[a-z]+[A-Za-z.]*\b").Select(m => m.Value).Where(k => Texts.Keys("en").Contains(k) || Texts.Keys("en").Contains(k + ".one")).ToList();
                Check(keys.Count == 0, $"{what} in {l.Code} shows no raw keys: " + string.Join(", ", keys));
            }
            await Renders<Format>("format page");
            await Renders<NotFound>("not-found page");
            await Renders<Home>("home page");
            state.SetLoaded(MakeSet(new TimerConfig(TimerMode.Total, 60), 50), "m");
            await Renders<Home>("home page with a set");
            state.Session = QuizSession.Create(state.Set!, new SessionOptions { Mode = StudyMode.Practice, UseTimer = true });
            await Renders<Play>("play page");
            state.Session.Finish(timeRanOut: false);
            await Renders<Results>("results page");
        }
        foreach (var l in Texts.Languages)
            foreach (var key in Texts.Keys(l.Code))
            {
                var t = new Texts(l.Code);
                var holes = System.Text.RegularExpressions.Regex.Matches(t[key], @"\{(\d)\}").Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(-1).Max() + 1;
                try { _ = holes > 0 ? t.F(key, Enumerable.Range(0, holes).Select(i => (object?)i).ToArray()) : t.F(key); }
                catch (FormatException) { Check(false, $"{l.Code}.json \"{key}\" can be filled in"); }
            }
    }

    static async Task PictureComponentTests()
    {
        var pics = new Picture[] { new("data:image/png;base64,AQ==", "Bark"), new("data:image/png;base64,Ag==", null), new("data:image/png;base64,Aw==", "Blade") };
        var q = new Question
        {
            Number = 1, Text = "Which tree?", Category = "A", AnswerText = "Oak", Images = pics, AnswerImages = [new("data:image/png;base64,BA==")],
            Choices = [new("Oak", null, true), new("Ash", null, false)],
        };
        var set = new QuizSet { Title = "Pics", Questions = [q], ShuffleChoices = false };
        var (r, state, _) = Setup();
        state.SetLoaded(set, "p");
        state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, ShuffleChoices = false });
        var id = await r.RenderAsync<Play>();
        var figs = r.Dom(id).Find("figure").ToList();
        Check(figs.Count == 3 && figs.Select(f => f.Find("figcaption").FirstOrDefault()?.Text).SequenceEqual(["Bark", null, "Blade"]), "three pictures with their captions");
        Check(figs[1].Find("img").Single().Attrs["alt"] == "Picture for the question 2", "a picture without caption gets a numbered alt text");
        await r.Click(id, b => b.Class.Contains("zoom-btn") && b.Find("img").Single().Attrs["src"].EndsWith("Ag=="));
        Check(r.Dom(id).Find("figure").Select(f => f.Class).SequenceEqual(["", "zoom", ""]), "a click enlarges one picture");
        await r.Click(id, b => b.Class.Contains("zoom-btn") && b.Find("img").Single().Attrs["src"].EndsWith("Ag=="));
        Check(r.Dom(id).Find("figure").All(f => f.Class == ""), "a second click makes it small again");
        await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("Oak"));
        Check(r.Dom(id).Find("img").Any(i => i.Class == "media" && i.Attrs["src"].EndsWith("BA==")), "the answer picture is shown after answering");
    }

    // -------------------------------------------------------------- components
    static async Task ComponentTests()
    {
        Section("Components");
        await HomeTests();
        await LanguageTests();
        await EveryPageInEveryLanguage();
        await PictureComponentTests();
        await UrlTests();
        await PlayTests();
        await ResultsTests();
    }

    static (TestRenderer r, AppState state, TestNav nav) Setup(Func<HttpClient>? http = null, string page = "", Texts? texts = null)
    {
        var nav = new TestNav();
        if (page != "") nav.NavigateTo(page);
        var state = new AppState();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(state)
            .AddSingleton<NavigationManager>(nav)
            .AddSingleton<IJSRuntime>(new FakeJs())
            .AddSingleton(texts ?? new Texts())
            .AddSingleton(http?.Invoke() ?? new HttpClient(new SampleHandler()) { BaseAddress = new Uri("http://localhost/") })
            .BuildServiceProvider();
        return (new TestRenderer(services), state, nav);
    }

    static async Task PickSample(TestRenderer r, int id, string name)
    {
        var select = r.Dom(id).Find("select").First(s => s.Attrs.GetValueOrDefault("id") == "sample");
        var option = select.Find("option").First(o => o.Text == name);
        await r.ChangeNode(select, option.Attrs["value"]);
    }

    /// <summary>The real samples.json with the GoF set, which is no longer in it, first: it has every feature the tests need.</summary>
    static byte[] ListWithGof() =>
        U(File.ReadAllText($"{Samples}/samples.json").Replace("\"samples\": [", "\"samples\": [ { \"name\": \"GoF design patterns\", \"url\": \"gof-patterns.zip\" },"));

    /// <summary>Serves that list, and answers everything else with <paramref name="f"/>.</summary>
    static HttpClient SamplesThen(Func<HttpRequestMessage, HttpResponseMessage> f) =>
        new(new FuncHandler(q => q.RequestUri!.AbsolutePath.EndsWith("/samples.json")
            ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(ListWithGof()) }
            : f(q))) { BaseAddress = new Uri("http://localhost/") };

    static string StartLabel(TestRenderer r, int id) => r.Dom(id).Find("button").First(b => b.Text.StartsWith("Start (")).Text;

    static async Task HomeTests()
    {
        var (r, state, nav) = Setup();
        var id = await r.RenderAsync<Home>();
        var dom = r.Dom(id);
        Check(dom.Text.Contains("Drop a .zip here"), "home shows the drop zone");
        int At(string text) => dom.Text.IndexOf(text, StringComparison.Ordinal);
        Check(At("Try a sample") is var a and >= 0 && At("from a web address") is var b && At("Drop a .zip here") is var c && a < b && b < c, "samples first, then the web address, then the drop zone");
        Check(!dom.Text.Contains("Choose how to study"), "options hidden before a set is loaded");
        Check(dom.Find("input").Any(n => n.Attrs.GetValueOrDefault("type") == "file"), "file input present");

        // load a sample from the list (HttpClient stub serves ListWithGof and the real zips)
        Check(dom.Find("option").Select(o => o.Text).SequenceEqual(["Choose a sample…", "GoF design patterns", "The Lord of the Rings", "Danske dagsommerfugle", "Danske træer og buske", "Æ synnejysk sproch", "Nordisk mytologi", "Harry Potter", "Disneyfilm fra de sidste 20 år", "Europe 2026"]), "sample list from samples.json: " + string.Join("|", dom.Find("option").Select(o => o.Text)));
        await PickSample(r, id, "GoF design patterns");
        dom = r.Dom(id);
        Check(state.Set?.Title == "GoF Design Patterns", "sample button loads the set: " + string.Join(";", r.Dom(id).Find("li").Select(x => x.Text)));
        Check(dom.Text.Contains("Choose how to study") && dom.Text.Contains("28 questions"), "options appear");
        Check(dom.Text.Contains("Use the set's timer (45 s per question)"), "timer checkbox shown with description");

        // default mode is Practice → 24 eligible
        Check(r.Dom(id).Find("select").First(s => s.Attrs.GetValueOrDefault("id") == "sample").Attrs.GetValueOrDefault("value") == "0", "the list shows the loaded sample");
        Check(r.Dom(id).Find("a").Any(a => a.Attrs.GetValueOrDefault("href") == "http://localhost/?zip=samples%2Fgof-patterns.zip"), "a sample's link uses its path in the app");
        Check(StartLabel(r, id) == "Start (23 questions)", "practice eligible count: " + StartLabel(r, id));
        await r.Click(id, b => b.Text.StartsWith("Flash cards"));
        Check(StartLabel(r, id) == "Start (28 questions)", "flashcards eligible count");
        await r.Click(id, b => b.Text == "Creational");
        Check(StartLabel(r, id) == "Start (6 questions)", "category filter updates count: " + StartLabel(r, id));
        await r.Change(id, n => n.Tag == "select" && n.Attrs.GetValueOrDefault("id") == "count", "5");
        Check(state.Options.QuestionCount == 5 && StartLabel(r, id) == "Start (5 questions)", "count select");
        await r.Click(id, b => b.Text == "Creational"); // un-toggle
        await r.Click(id, b => b.Text.StartsWith("Quiz"));
        Check(state.Options.Mode == StudyMode.Quiz, "quiz mode selected");
        var timerBox = r.Dom(id).Find("input").First(n => n.Attrs.GetValueOrDefault("type") == "checkbox" && n.Parent!.Text.Contains("timer"));
        await r.ChangeNode(timerBox, false);
        Check(!state.Options.UseTimer, "timer can be switched off");
        await r.Click(id, b => b.Text.StartsWith("Start ("));
        Check(nav.Uri.EndsWith("/play") && state.Session is { } s && s.Mode == StudyMode.Quiz && s.Items.Count == 5 && s.ActiveTimer is null, "start creates session and navigates: " + nav.Uri);

        // error path: not a valid file
        var (r2, state2, _) = Setup(() => SamplesThen(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(U("not json")) }));
        var id2 = await r2.RenderAsync<Home>();
        await PickSample(r2, id2, "GoF design patterns");
        var d2 = r2.Dom(id2);
        Check(d2.Text.Contains("could not be loaded") && state2.Set is null, "bad sample shows error alert: " + d2.Find("li").FirstOrDefault()?.Text);
        var (r3, _, _) = Setup(() => SamplesThen(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)));
        var id3 = await r3.RenderAsync<Home>();
        await PickSample(r3, id3, "GoF design patterns");
        Check(r3.Dom(id3).Text.Contains("Could not read") && r3.Dom(id3).Text.Contains("(file not found)"), "HTTP 404 shows friendly message: " + r3.Dom(id3).Text.Length);
        var (r5, _, _) = Setup(() => new HttpClient(new FuncHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound))) { BaseAddress = new Uri("http://localhost/") });
        var id5 = await r5.RenderAsync<Home>();
        Check(!r5.Dom(id5).Find("select").Any(s => s.Attrs.GetValueOrDefault("id") == "sample") && r5.Errors.Count == 0, "no sample list when samples.json is missing");

        // warnings are surfaced
        var (r4, state4, _) = Setup();
        state4.SetLoaded(QuizSetLoader.Load(U("""{"title":"W","questions":[{"question":"Q","answer":"A","image":"x.png"}]}"""), "w.json").Set!, "w.json");
        var id4 = await r4.RenderAsync<Home>();
        Check(r4.Dom(id4).Text.Contains("1 warning while loading"), "warnings shown");
        Check(r4.Dom(id4).Find("button").Any(b => b.Text.StartsWith("Practice") && b.Attrs.ContainsKey("disabled")), "practice disabled when no choice questions");
        Check(state4.Options.Mode == StudyMode.Flashcards, "defaults to flash cards when nothing has choices");
    }

    static async Task UrlTests()
    {
        Section("Question sets from a web address");
        const string app = "https://kreaton.github.io/QuizTrainer/";
        void Parses(string text, string? expected, string from = app) =>
            Check(QuizUrl.Parse(text, from)?.AbsoluteUri == expected, $"address {text} -> {QuizUrl.Parse(text, from)?.AbsoluteUri ?? "(none)"}");
        Parses(" https://a.example/x/my set.zip ", "https://a.example/x/my%20set.zip");
        Parses("a.example/x.zip", "https://a.example/x.zip");
        Parses("samples/lotr.zip", app + "samples/lotr.zip");
        Parses("http://a.example/x.zip", "https://a.example/x.zip");
        Parses("http://localhost:81/x.zip", "http://localhost:81/x.zip");
        Parses("http://a.example/x.zip", "http://a.example/x.zip", "http://localhost:5203/");
        Parses("https://github.com/o/r/blob/main/d/x.zip", "https://raw.githubusercontent.com/o/r/main/d/x.zip");
        Parses("https://github.com/o/r/raw/main/x.zip", "https://raw.githubusercontent.com/o/r/main/x.zip");
        Parses("https://github.com/o/r/releases/download/v1/x.zip", "https://github.com/o/r/releases/download/v1/x.zip");
        Parses("", null);
        Parses("file:///c:/x.zip", null);
        Parses("javascript:alert(1)", null);
        Parses("data:application/zip;base64,AAAA", null);

        Check(QuizUrl.FromPage(app) is null && QuizUrl.FromPage(app + "?zip=") is null && QuizUrl.FromPage(app + "?x=1") is null, "no zip parameter");
        Check(QuizUrl.FromPage(app + "?x=1&ZIP=https%3A%2F%2Fa.example%2Fx.zip%3Fa%3D1%26b%3D2") == "https://a.example/x.zip?a=1&b=2", "encoded zip parameter");
        Check(QuizUrl.FromPage(app + "?zip=https://a.example/a+b.zip") == "https://a.example/a+b.zip", "plain zip parameter");
        var odd = new Uri("https://a.example/a%20b.zip?t=1&u=2#x");
        Check(QuizUrl.FromPage(QuizUrl.PageLink(app, odd)) == odd.AbsoluteUri, "page link round trip");
        Check(QuizUrl.PageLink(app, new Uri(app + "samples/a b.zip")) == app + "?zip=samples%2Fa%2520b.zip", "a file in the app is linked by its path");
        Check(QuizUrl.Parse(QuizUrl.FromPage(QuizUrl.PageLink(app, new Uri(app + "samples/x.zip"))), app)?.AbsoluteUri == app + "samples/x.zip", "relative page link round trip");

        // opened with ?zip=
        var asked = new List<string>();
        HttpClient Serve(Func<HttpResponseMessage> answer) => new(new FuncHandler(q => { asked.Add(q.RequestUri!.AbsoluteUri); return answer(); })) { BaseAddress = new Uri("http://localhost/") };
        HttpResponseMessage Ok(byte[] b, string type = "application/zip")
        {
            var c = new ByteArrayContent(b);
            c.Headers.ContentType = new(type);
            return new(System.Net.HttpStatusCode.OK) { Content = c };
        }
        var lotr = File.ReadAllBytes($"{Samples}/lotr.zip");
        var (r, state, nav) = Setup(() => Serve(() => Ok(lotr)), "?zip=https%3A%2F%2Fa.example%2Flotr.zip");
        var id = await r.RenderAsync<Home>();
        List<string> Zips() => asked.Where(a => !a.Contains("/samples.json?v=")).ToList();
        Check(Zips().SequenceEqual(["https://a.example/lotr.zip"]) && state.Set?.Questions.Count == 25, "?zip= loads the set at start: " + string.Join(", ", asked));
        Check(r.Dom(id).Text.Contains("Loaded from a.example") && r.Dom(id).Find("a").Any(a => a.Attrs.GetValueOrDefault("href") == "http://localhost/?zip=https%3A%2F%2Fa.example%2Flotr.zip"), "shows the source and a direct link");
        var (kept, options) = (state.Set, state.Options);
        var id2 = await r.RenderAsync<Home>();
        Check(Zips().Count == 1 && asked.Count == 2 && ReferenceEquals(kept, state.Set) && ReferenceEquals(options, state.Options), "returning to the page does not download again");

        // typed address
        var (r2, state2, _) = Setup();
        id2 = await r2.RenderAsync<Home>();
        async Task Submit(string text)
        {
            await r2.Change(id2, n => n.Attrs.GetValueOrDefault("id") == "zip-url", text);
            await r2.Submit(id2);
        }
        await r2.Submit(id2);
        Check(r2.Dom(id2).Text.Contains("Type the web address"), "empty address is explained");
        await Submit("ftp://a.example/x.zip");
        Check(r2.Dom(id2).Text.Contains("is not a web address"), "unusable address is explained");
        await Submit("samples/lotr.zip");
        Check(state2.Set?.Questions.Count == 25 && !r2.Dom(id2).Text.Contains("could not be loaded"), "typed address loads the set");
        await PickSample(r2, id2, "GoF design patterns");
        Check(state2.SourceUrl?.AbsoluteUri == "http://localhost/samples/gof-patterns.zip" && state2.Set?.Questions.Count == 28, "a sample replaces the typed set");
        var upload = new AppState();
        upload.SetLoaded(state2.Set!, "x.zip");
        Check(upload.SourceUrl is null, "a file from the device has no address");

        // failures
        async Task Fails(Func<HttpResponseMessage> answer, string expected)
        {
            var (f, s, _) = Setup(() => Serve(answer), "?zip=https://a.example/x.zip");
            var fid = await f.RenderAsync<Home>();
            Check(s.Set is null && f.Errors.Count == 0 && f.Dom(fid).Text.Contains(expected), "download failure says: " + expected);
        }
        await Fails(() => new(System.Net.HttpStatusCode.NotFound), "404 (file not found)");
        await Fails(() => throw new HttpRequestException("Failed to fetch"), "CORS");
        await Fails(() => throw new TaskCanceledException(), "No answer from a.example");
        await Fails(() => Ok(U("<html>"), "text/html"), "leads to a web page");
        await Fails(() => { var m = Ok([]); m.Content.Headers.ContentLength = 61L << 20; return m; }, "larger than 60 MB");
        var tooLong = false;
        using (var http = Serve(() => { var m = Ok(new byte[3 << 20]); m.Content.Headers.ContentLength = null; return m; }))
            try { await QuizUrl.DownloadAsync(http, new Uri("https://a.example/x.zip"), 2 << 20); } catch (IOException) { tooLong = true; }
        Check(tooLong, "size limit also holds without a Content-Length");
    }

    static Question[] SimpleQs() =>
    [
        new() { Number = 1, Text = "First?", Category = "A", AnswerText = "Yes", Choices = [new("Yes", null, true), new("No", null, false), new("Maybe", null, false)], Explanation = "Because." },
        new() { Number = 2, Text = "Second (multi)?", Category = "B", AnswerText = "X\nY", Choices = [new("X", null, true), new("Y", null, true), new("Z", null, false)] },
        new() { Number = 3, Text = "Third card", Category = "B", AnswerText = "Back of card", Explanation = "Detail" },
    ];

    static QuizSet MakeSet(TimerConfig? timer = null, int? pass = null) =>
        new() { Title = "Mini", Questions = SimpleQs(), Timer = timer, PassPercent = pass, ShuffleChoices = false, ShuffleQuestions = false };

    static async Task PlayTests()
    {
        // ---- practice, no timer
        {
            var (r, state, nav) = Setup();
            var set = MakeSet(pass: 50);
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, ShuffleQuestions = false, ShuffleChoices = false });
            var id = await r.RenderAsync<Play>();
            var d = r.Dom(id);
            Check(d.Text.Contains("Question 1 of 2"), "practice: 2 eligible questions (flash-only excluded)");
            Check(d.Find("button").Count(b => b.Class.Contains("choice")) == 3, "3 choices rendered");
            Check(!d.Text.Contains("⏱"), "no timer UI when timer off");
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("No"));
            d = r.Dom(id);
            Check(d.Text.Contains("Not quite") && d.Text.Contains("Correct answer: Yes") && d.Text.Contains("Because."), "wrong answer feedback");
            Check(d.Find("button").Where(b => b.Class.Contains("choice")).All(b => b.Attrs.ContainsKey("disabled")), "choices locked after answering");
            Check(d.Find("button").Any(b => b.Class.Contains("choice") && b.Class.Contains("correct")) && d.Find("button").Any(b => b.Class.Contains("choice") && b.Class.Contains("wrong")), "correct/wrong highlighted");
            await r.Click(id, b => b.Text == "Next");
            d = r.Dom(id);
            Check(d.Text.Contains("Question 2 of 2") && d.Text.Contains("Select all that apply"), "advances to the multi question");
            Check(d.Find("button").Any(b => b.Text == "Check answer" && b.Attrs.ContainsKey("disabled")), "Check answer disabled until something is picked");
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("X"));
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("Y"));
            Check(r.Dom(id).Find("button").Count(b => b.Class.Contains("picked")) == 2, "multi select toggles");
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("Y")); // deselect
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("Y")); // reselect
            await r.Click(id, b => b.Text == "Check answer");
            d = r.Dom(id);
            Check(d.Text.Contains("Correct!"), "multi correct feedback");
            Check(d.Find("button").Any(b => b.Text == "Finish"), "last question shows Finish");
            await r.Click(id, b => b.Text == "Finish");
            Check(nav.Uri.EndsWith("/results") && state.Session!.IsFinished, "finish → results");
            var sum = state.Session.Summarize();
            Check(sum.Correct == 1 && sum.Wrong == 1 && sum.Passed == true, $"tally {sum.Correct}/{sum.Wrong} passed={sum.Passed}");
        }

        // ---- quiz mode: no feedback, skip, select-then-next
        {
            var (r, state, nav) = Setup();
            var set = MakeSet();
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Quiz, ShuffleQuestions = false, ShuffleChoices = false });
            var id = await r.RenderAsync<Play>();
            Check(!r.Dom(id).Text.Contains("✔ 0"), "quiz mode hides the running tally");
            Check(r.Dom(id).Find("button").Any(b => b.Text == "Next" && b.Attrs.ContainsKey("disabled")), "Next disabled until a choice is picked");
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("No"));
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("Yes")); // change mind
            Check(r.Dom(id).Find("button").Count(b => b.Class.Contains("picked")) == 1, "single choice is exclusive");
            await r.Click(id, b => b.Text == "Next");
            var d = r.Dom(id);
            Check(d.Text.Contains("Question 2 of 2") && !d.Text.Contains("Correct!"), "no feedback in quiz mode");
            await r.Click(id, b => b.Text == "Skip");
            Check(nav.Uri.EndsWith("/results"), "skip on last question finishes");
            var sum = state.Session!.Summarize();
            Check(sum is { Correct: 1, Skipped: 1 }, "quiz tally");
        }

        // ---- flash cards
        {
            var (r, state, nav) = Setup();
            var set = MakeSet();
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Flashcards, ShuffleQuestions = false, ShuffleChoices = false });
            var id = await r.RenderAsync<Play>();
            var d = r.Dom(id);
            Check(d.Text.Contains("Question 1 of 3") && !d.Find("div").Any(n => n.Class.Contains("answer-panel")), "flashcard front hides the answer");
            await r.Click(id, b => b.Text == "Show answer");
            Check(r.Dom(id).Find("div").Any(n => n.Class.Contains("answer-panel") && n.Text.Contains("Yes")), "answer revealed");
            await r.Click(id, b => b.Text.Contains("Missed it"));
            await r.Click(id, b => b.Text == "Show answer");
            await r.Click(id, b => b.Text.Contains("Got it"));
            Check(r.Dom(id).Text.Contains("Question 3 of 3"), "grading advances");
            await r.Click(id, b => b.Text == "Show answer");
            Check(r.Dom(id).Text.Contains("Back of card") && r.Dom(id).Text.Contains("Detail"), "flashcard-only question shows answer + explanation");
            await r.Click(id, b => b.Text.Contains("Got it"));
            var sum = state.Session!.Summarize();
            Check(nav.Uri.EndsWith("/results") && sum is { Correct: 2, Wrong: 1 }, "flashcard tally");
        }

        // ---- end session early
        {
            var (r, state, nav) = Setup();
            var set = MakeSet();
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Flashcards, ShuffleQuestions = false });
            var id = await r.RenderAsync<Play>();
            await r.Click(id, b => b.Text == "End session");
            Check(nav.Uri.EndsWith("/results") && state.Session!.Summarize().Skipped == 3, "End session → results with skipped");
        }

        // ---- redirects
        {
            var (r, _, nav) = Setup();
            await r.RenderAsync<Play>();
            Check(nav.Uri == "http://localhost/", "play without session redirects home: " + nav.Uri);
            var (r2, _, nav2) = Setup();
            await r2.RenderAsync<Results>();
            Check(nav2.Uri == "http://localhost/", "results without session redirects home");
        }

        // ---- per-question timer, practice mode
        {
            var (r, state, nav) = Setup();
            var set = MakeSet(new TimerConfig(TimerMode.PerQuestion, 1));
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, UseTimer = true, ShuffleQuestions = false, ShuffleChoices = false });
            var id = await r.RenderAsync<Play>();
            Check(r.Dom(id).Text.Contains("⏱ 1 s"), "timer shown: " + string.Join("|", r.Dom(id).Find("div").Where(n => n.Class.Contains("timer")).Select(n => n.Text)));
            await Task.Delay(1700);
            var d = r.Dom(id);
            var item = state.Session!.Items[0];
            Check(item.Outcome == Outcome.TimedOut, "question timed out: " + item.Outcome);
            Check(d.Text.Contains("Time's up") && d.Text.Contains("Correct answer: Yes"), "time's up feedback shown");
            await r.Click(id, b => b.Text == "Next");
            d = r.Dom(id);
            Check(d.Text.Contains("Question 2 of 2") && state.Session.Items[1].Outcome == Outcome.Pending, "timer restarts on next question");
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("X"));
            await Task.Delay(1500);
            Check(state.Session.Items[1].Outcome == Outcome.Wrong && state.Session.Items[1].Selected.Count == 1, "partial pick graded at timeout: " + state.Session.Items[1].Outcome);
            await r.Click(id, b => b.Text == "Finish");
            Check(nav.Uri.EndsWith("/results"), "finished");
            await Task.Delay(500);
            Check(r.Errors.Count == 0, "no renderer exceptions: " + string.Join(";", r.Errors.Select(e => e.Message)));
        }

        // ---- per-question timer, quiz mode auto-advances
        {
            var (r, state, nav) = Setup();
            var set = MakeSet(new TimerConfig(TimerMode.PerQuestion, 1));
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Quiz, UseTimer = true, ShuffleQuestions = false, ShuffleChoices = false });
            await r.RenderAsync<Play>();
            await Task.Delay(1500);
            Check(state.Session!.Index == 1 && state.Session.Items[0].Outcome == Outcome.TimedOut, "quiz auto-advances on timeout");
            await Task.Delay(1400);
            Check(state.Session.IsFinished && nav.Uri.EndsWith("/results"), "…and finishes after the last timeout: " + nav.Uri);
            Check(state.Session.Summarize().TimedOut == 2, "two timeouts");
            Check(r.Errors.Count == 0, "no renderer exceptions: " + string.Join(";", r.Errors.Select(e => e.Message)));
        }

        // ---- flashcard timer: timer stops on flip; timeout flips and counts as missed
        {
            var (r, state, _) = Setup();
            var set = MakeSet(new TimerConfig(TimerMode.PerQuestion, 1));
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Flashcards, UseTimer = true, ShuffleQuestions = false });
            var id = await r.RenderAsync<Play>();
            await r.Click(id, b => b.Text == "Show answer");
            await Task.Delay(1500);
            Check(state.Session!.Items[0].Outcome == Outcome.Pending && r.Dom(id).Text.Contains("Got it"), "timer stops once the card is flipped");
            await r.Click(id, b => b.Text.Contains("Got it"));
            await Task.Delay(1500);
            var d = r.Dom(id);
            Check(state.Session.Items[1].Outcome == Outcome.TimedOut && d.Text.Contains("Time's up") && d.Find("div").Any(n => n.Class.Contains("answer-panel")), "flashcard timeout flips the card");
            Check(!d.Find("button").Any(b => b.Text.Contains("Got it")), "no self-grading after a timeout");
        }

        // ---- total timer ends the session
        {
            var (r, state, nav) = Setup();
            var set = MakeSet(new TimerConfig(TimerMode.Total, 2));
            state.SetLoaded(set, "m");
            state.Session = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, UseTimer = true, ShuffleQuestions = false, ShuffleChoices = false });
            var id = await r.RenderAsync<Play>();
            Check(r.Dom(id).Text.Contains("Session time left: 0:02"), "total countdown shown: " + string.Join("|", r.Dom(id).Find("div").Where(n => n.Class.Contains("timer")).Select(n => n.Text)));
            await r.Click(id, b => b.Class.Contains("choice") && b.Text.Contains("Yes"));
            await Task.Delay(2600);
            Check(state.Session!.IsFinished && nav.Uri.EndsWith("/results"), "total timer finished the session");
            var sum = state.Session.Summarize();
            Check(sum is { Correct: 1, TimedOut: 1 }, $"answered stays, rest timed out ({sum.Correct}/{sum.TimedOut})");
        }
    }

    static async Task ResultsTests()
    {
        var (r, state, nav) = Setup();
        var set = MakeSet(pass: 60);
        state.SetLoaded(set, "m");
        var s = QuizSession.Create(set, new SessionOptions { Mode = StudyMode.Practice, ShuffleQuestions = false, ShuffleChoices = false });
        s.AnswerChoices([0], TimeSpan.FromSeconds(4)); s.Next();
        s.AnswerChoices([0], TimeSpan.FromSeconds(5)); s.Next();
        state.Session = s;
        var id = await r.RenderAsync<Results>();
        var d = r.Dom(id);
        Check(d.Text.Contains("50%") && d.Text.Contains("1 / 2"), "percent and ratio");
        Check(d.Text.Contains("Not passed") && d.Text.Contains("60% needed"), "pass/fail badge");
        Check(d.Text.Contains("By category"), "category breakdown");
        Check(d.Text.Contains("Correct answer") && d.Text.Contains("Your answer"), "review shows your answer and the right one");
        Check(d.Text.Contains("9 s"), "time spent shown");
        await r.Change(id, n => n.Tag == "input" && n.Attrs.GetValueOrDefault("type") == "checkbox", true);
        Check(r.Dom(id).Find("details").Count() == 1, "filter: only missed");
        await r.Click(id, b => b.Text.StartsWith("Retry the 1 missed"));
        Check(nav.Uri.EndsWith("/play") && state.Session is { } retry && retry.Items.Count == 1 && retry.Items[0].Question.Number == 2, "retry missed creates a fresh session");
        state.Session = s;
        var id2 = await r.RenderAsync<Results>();
        await r.Click(id2, b => b.Text.StartsWith("Again with"));
        Check(state.Session != s && state.Session!.Items.Count == 2 && state.Session.Items.All(i => i.Outcome == Outcome.Pending), "again → new session");
    }

    // ============================================================ test plumbing
    sealed class TestNav : NavigationManager
    {
        public TestNav() => Initialize("http://localhost/", "http://localhost/");
        protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).ToString();
    }

    sealed class FakeJs : IJSRuntime
    {
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => default;
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken ct, object?[]? args) => default;
    }

    sealed class FuncHandler(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(f(request));
    }

    sealed class SampleHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var file = Path.Combine(Samples, request.RequestUri!.AbsolutePath.Replace("/samples/", ""));
            return Task.FromResult(File.Exists(file)
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(file.EndsWith("samples.json") ? ListWithGof() : File.ReadAllBytes(file)) }
                : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }

    sealed record Raw(string Html);

    sealed class Node
    {
        public string Tag = "";
        public Dictionary<string, string> Attrs = new();
        public Dictionary<string, ulong> Handlers = new();
        public List<object> Children = new();
        public Node? Parent;
        public string Class => Attrs.GetValueOrDefault("class") ?? "";
        public string Text
        {
            get
            {
                var sb = new StringBuilder();
                void Walk(Node n) { foreach (var c in n.Children) { if (c is Node k) { Walk(k); sb.Append(' '); } else if (c is Raw r) sb.Append(System.Text.RegularExpressions.Regex.Replace(r.Html, "<[^>]+>", " ")); else sb.Append(c); } }
                Walk(this);
                return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            }
        }
        static readonly HashSet<string> Void = ["img", "input", "br", "hr", "link", "meta"];
        public string ToHtml()
        {
            var sb = new StringBuilder();
            void W(object o)
            {
                switch (o)
                {
                    case string t: sb.Append(System.Net.WebUtility.HtmlEncode(t)); break;
                    case Raw r: sb.Append(r.Html); break;
                    case Node n:
                        if (n.Tag == "#root") { foreach (var c in n.Children) W(c); break; }
                        sb.Append('<').Append(n.Tag);
                        foreach (var (k, v) in n.Attrs) sb.Append(' ').Append(k).Append("=\"").Append(System.Net.WebUtility.HtmlEncode(v)).Append('"');
                        sb.Append('>');
                        if (!Void.Contains(n.Tag)) { foreach (var c in n.Children) W(c); sb.Append("</").Append(n.Tag).Append('>'); }
                        break;
                }
            }
            W(this);
            return sb.ToString();
        }
        public IEnumerable<Node> Find(string tag) => All().Where(n => n.Tag == tag);
        public IEnumerable<Node> All() { foreach (var c in Children.OfType<Node>()) { yield return c; foreach (var x in c.All()) yield return x; } }
    }

    sealed class TestRenderer(IServiceProvider sp) : Renderer(sp, NullLoggerFactory.Instance)
    {
        public List<Exception> Errors { get; } = new();
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        protected override void HandleException(Exception exception) => Errors.Add(exception);
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        public async Task<int> RenderAsync<T>() where T : IComponent
        {
            var id = 0;
            await Dispatcher.InvokeAsync(async () =>
            {
                var c = InstantiateComponent(typeof(T));
                id = AssignRootComponentId(c);
                await RenderRootComponentAsync(id, ParameterView.Empty);
            });
            return id;
        }

        public Node Dom(int componentId)
        {
            var root = new Node { Tag = "#root" };
            Build(componentId, root);
            return root;
        }

        void Build(int componentId, Node into)
        {
            var frames = GetCurrentRenderTreeFrames(componentId);
            Walk(frames.Array, 0, frames.Count, into);
        }

        void Walk(RenderTreeFrame[] f, int start, int end, Node into)
        {
            var i = start;
            while (i < end)
            {
                var fr = f[i];
                switch (fr.FrameType)
                {
                    case RenderTreeFrameType.Element:
                    {
                        var n = new Node { Tag = fr.ElementName, Parent = into };
                        var endEl = i + fr.ElementSubtreeLength;
                        var j = i + 1;
                        while (j < endEl && f[j].FrameType == RenderTreeFrameType.Attribute)
                        {
                            var a = f[j];
                            if (a.AttributeEventHandlerId != 0) n.Handlers[a.AttributeName] = a.AttributeEventHandlerId;
                            else n.Attrs[a.AttributeName] = a.AttributeValue?.ToString() ?? "";
                            j++;
                        }
                        Walk(f, j, endEl, n);
                        into.Children.Add(n);
                        i = endEl;
                        break;
                    }
                    case RenderTreeFrameType.Text: into.Children.Add(fr.TextContent); i++; break;
                    case RenderTreeFrameType.Markup: into.Children.Add(new Raw(fr.MarkupContent)); i++; break;
                    case RenderTreeFrameType.Component: Build(fr.ComponentId, into); i += fr.ComponentSubtreeLength; break;
                    case RenderTreeFrameType.Region: Walk(f, i + 1, i + fr.RegionSubtreeLength, into); i += fr.RegionSubtreeLength; break;
                    default: i++; break;
                }
            }
        }

        public async Task Click(int componentId, Func<Node, bool> pick)
        {
            var node = Dom(componentId).Find("button").FirstOrDefault(pick)
                ?? throw new InvalidOperationException("No button matched. Buttons: " + string.Join(" | ", Dom(componentId).Find("button").Select(b => b.Text)));
            if (node.Attrs.ContainsKey("disabled")) throw new InvalidOperationException($"Button '{node.Text}' is disabled.");
            await Fire(node, "onclick", new MouseEventArgs());
        }

        public async Task Change(int componentId, Func<Node, bool> pick, object value)
        {
            var node = Dom(componentId).All().FirstOrDefault(pick) ?? throw new InvalidOperationException("No element matched.");
            await ChangeNode(node, value);
        }

        public Task Submit(int componentId) => Fire(Dom(componentId).Find("form").First(), "onsubmit", EventArgs.Empty);

        public Task ChangeNode(Node node, object value) => Fire(node, "onchange", new ChangeEventArgs { Value = value });

        async Task Fire(Node node, string eventName, EventArgs args)
        {
            if (!node.Handlers.TryGetValue(eventName, out var handler)) throw new InvalidOperationException($"<{node.Tag}> has no {eventName}.");
            await Dispatcher.InvokeAsync(() => DispatchEventAsync(handler, null, args));
        }
    }
}
