# Quiz Trainer

![Blazor WebAssembly](https://img.shields.io/badge/Blazor-WebAssembly-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)
![Installable web app](https://img.shields.io/badge/PWA-installable-lightgrey)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[![GitHub stars](https://img.shields.io/github/stars/kreaton/QuizTrainer?style=flat&logo=github&color=yellow)](https://github.com/kreaton/QuizTrainer/stargazers)

⭐ If Quiz Trainer helps you learn something, [star it on GitHub](https://github.com/kreaton/QuizTrainer). It's free, made by one developer, and stars are how other people find it. I'd also be grateful if you [buy me a coffee ☕](https://www.buymeacoffee.com/phejndorf) to show your appreciation.

![Quiz Trainer: the start page, where you load a question set](images/banner.png)

**Turn your own questions and pictures into flash cards, multiple choice practice and timed quizzes.**

▶️ **Try it:** <https://kreaton.github.io/QuizTrainer/>

It is a Blazor WebAssembly app (.NET 10) that runs entirely in the browser, with no server or backend. You write a question set as a folder with a `quiz.json` and optional pictures, zip it, and drop the zip on the web page. You can also load a zip from a web address. The file is read by your browser only and is never uploaded.

## What's in it

- **Flash cards**: flip the card, grade yourself "Got it" or "Missed it".
- **Practice**: multiple choice with instant feedback and explanations.
- **Quiz**: multiple choice, results only at the end.
- Questions come in random order (optional), with optional pictures and code snippets. A question or an answer can show several pictures side by side, each with a caption; click one to enlarge it.
- The interface is in **English or Danish**: it follows the browser's language, and the menu at the top right changes it (the choice is remembered). More languages can be added, see [Interface languages](#interface-languages).
- A tally at the end: score, pass/fail, per-category breakdown, a review of every question, and a "retry the ones I missed" button.
- An **optional timer that lives in the question set file**: per question or for the whole session.

Eight sample sets are built in. Pick one from the list on the start page; the list is read from [`samples.json`](src/QuizTrainer/wwwroot/samples/samples.json), see [The sample list](#the-sample-list).

| Set | Questions | Shows off |
|---|---|---|
| The Lord of the Rings | 25 | One countdown for the whole session |
| Danske dagsommerfugle | 99 | Photos on both the question and the answer: name the butterfly (names and descriptions in Danish). Photos and texts are from [lepidoptera.dk](https://www.lepidoptera.dk/) and are not covered by this project's licence, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |
| Danske træer og buske | 143 | Photos of whole trees, bark, leaves and fruits, also several at once with captions: name the tree or shrub (in Danish). The photos are from Wikimedia Commons, each under its own free licence, see `CREDITS.md` inside the zip and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |
| Æ synnejysk sproch | 100 | Text only: words, expressions and grammar of the South Jutlandic dialect (in Danish). Sources are in `CREDITS.md` inside the zip |
| Nordisk mytologi | 100 | Text only: the gods, giants, places and myths of Norse mythology (in Danish) |
| Harry Potter | 100 | The books and films (in Danish), with pictures on the question or the answer. The photos are from Wikimedia Commons, each under its own free licence, see `CREDITS.md` inside the zip and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |
| Disneyfilm fra de sidste 20 år | 100 | Disney and Pixar films from 2007 to 2025 (in Danish), with pictures of the real animals, places and people behind them. The photos are from Wikimedia Commons, see `CREDITS.md` inside the zip and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |
| Europe 2026 | 25 | A bare `.json` file without a zip, one countdown for the whole session. Current affairs as of 21 December 2026 |

The Lord of the Rings is also in [`samples/`](samples) as a plain folder, so you can copy it as a starting point. So is a set on the GoF design patterns, with diagrams, code snippets, several correct answers and a timer per question. That one is not in the list, but [this link opens it](https://kreaton.github.io/QuizTrainer/?zip=samples/gof-patterns.zip).

## Make your own question set

1. Create a folder with a `quiz.json` and, if you want pictures, an `images` folder:

   ```
   my-set/
     quiz.json
     images/
       diagram.png
   ```
2. Zip it. Either zip the folder itself or its contents; both work.
   * Windows: right-click the folder, *Send to, Compressed (zipped) folder*, or in PowerShell
     `Compress-Archive -Path my-set\* -DestinationPath my-set.zip`
   * macOS: right-click the folder, *Compress*. Linux: `cd my-set && zip -r ../my-set.zip .`
3. Open the app and drop the zip on the drop zone (or click it to choose the file).

A bare `quiz.json` also works if you have no pictures.

### Load a set from a web address

Put the zip somewhere on the web, then either paste its address into the field on the start page, or add it to the app's own address as `?zip=` so the set is loaded as soon as the app opens:

```
https://kreaton.github.io/QuizTrainer/?zip=https://raw.githubusercontent.com/kreaton/QuizTrainer/main/src/QuizTrainer/wwwroot/samples/lotr.zip
```

After loading, the start page shows a "link that opens this set" that you can share.

* The browser fetches the file directly, so the site it is on must allow other pages to read its files (CORS). GitHub Pages and files in a public GitHub repository do (ordinary `github.com/…/blob/…` and `/raw/…` links work too); GitHub *release* downloads and many file-sharing sites do not.
* If the zip's address contains `&`, `#` or `%`, it must be URL-encoded in `?zip=`. The link on the start page already is.
* A path without a host is relative to the app: `?zip=samples/lotr.zip`.

If the file has a problem the app lists exactly what to fix (for example
*Question 7 ("Which pattern ensures a class has only one…"): answer "Singelton" does not match any choice*).

### `quiz.json`

```json
{
  "title": "Capitals",
  "description": "A tiny example set",
  "timer": { "mode": "perQuestion", "seconds": 20 },
  "settings": { "passPercent": 70 },
  "questions": [
    {
      "question": "What is the capital of Denmark?",
      "choices": ["Copenhagen", "Aarhus", "Odense", "Aalborg"],
      "answer": "Copenhagen",
      "category": "Europe",
      "explanation": "Copenhagen is on the island of Zealand."
    },
    {
      "question": "Which of these flags is Denmark's?",
      "image": "images/flags.svg",
      "choices": [
        { "text": "Top left", "correct": true },
        { "text": "Top right" },
        { "text": "Bottom left" }
      ]
    },
    {
      "question": "Which city do these two pictures show?",
      "images": [
        { "image": "images/harbour.jpg", "caption": "The harbour" },
        { "image": "images/tower.jpg", "caption": "A tower" }
      ],
      "choices": ["Copenhagen", "Stockholm", "Oslo"],
      "answer": "Copenhagen"
    },
    {
      "question": "Name the longest river in Europe.",
      "answer": "The Volga",
      "timeSeconds": 40
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `title`, `description`, `author`, `version` | Shown on the start screen. `title` is recommended. |
| `timer` | Optional. `mode` is `"perQuestion"` (default) or `"total"`; `seconds` is the limit. Leave it out for an untimed set. The learner can switch it off before starting. |
| `settings` | Optional. `shuffleQuestions` and `shuffleChoices` (default `true`); `passPercent` (1 to 100) shows Passed / Not passed. |
| `questions[].question` | The prompt. Required. |
| `questions[].choices` | Optional list of texts, or objects `{ "text", "image", "correct" }` (mixing is fine). Leave out for a flash-card-only question. |
| `questions[].answer` | With `choices`: the text (case ignored) of the correct choice, or a list of texts when several are correct. Without `choices`: the back of the flash card. |
| `questions[].image`, `answerImage` | Picture shown with the question / with the answer. Path inside the zip, relative to `quiz.json`. png, jpg, gif, webp, svg, bmp, avif. Either may also be a **list** of pictures, and each picture may be `{ "image": "path", "caption": "text" }` to show a caption under it. |
| `questions[].images`, `answerImages` | The same as `image` / `answerImage` (use whichever reads better; if both are given, `image` comes first). At most 12 pictures per question or answer. |
| `questions[].code` | A code snippet, shown in a monospace block. |
| `questions[].explanation` | Shown after answering. |
| `questions[].category` | Lets the learner filter by category and see a score per category. |
| `questions[].timeSeconds` | Overrides a `perQuestion` timer for this one question. |
| `questions[].fixedOrder` | `true` keeps the choices in the order written (for "All of the above"). |

Rules worth knowing:

* Several correct answers make a "select all that apply" question. It is graded all or nothing.
* Choices that are only a picture need `"correct": true` instead of `answer` (there is no text to match).
* If a choice has `"correct": true`, `answer` becomes free text for the flash card back.
* The file may contain `// comments` and trailing commas, and property names are case-insensitive.
* For editor completion and validation, add `"$schema": "path/to/quizset.schema.json"` (the schema is in [`docs/`](docs)).

Files written before pictures could be lists still work unchanged: a single path is simply a list of one.

### How the timer behaves

| Timer | Practice / Quiz | Flash cards |
|---|---|---|
| `perQuestion` | When time is up the current selection (if any) is graded, otherwise the question counts as *timed out*. Practice shows the answer; Quiz moves on by itself. | The card flips and counts as missed. The clock stops once you flip the card yourself. |
| `total` | One countdown for the session. At zero the session ends and unanswered questions count as timed out. | Same. |

### Limits

Zip file or download up to 60 MB; `quiz.json` up to 5 MB; each picture up to 10 MB; up to 5000 files and 5000 questions.
Pictures must be inside the zip (external URLs are ignored on purpose).

## The sample list

The list of samples on the start page comes from `src/QuizTrainer/wwwroot/samples/samples.json`, served as `samples/samples.json`:

```jsonc
{
  "samples": [
    { "name": "The Lord of the Rings", "url": "lotr.zip" },
    { "name": "A set on another site", "url": "https://example.com/sets/my-set.zip" }
  ]
}
```

* `name` is shown in the list, in the order written.
* `url` is relative to `samples.json` (so `lotr.zip` is the file next to it), or a full address of a zip on another site. A bare `.json` file works too. A remote zip is downloaded like a [set from a web address](#load-a-set-from-a-web-address), so that site must allow it (CORS).
* Entries without a usable `name` and `url` are skipped. Without a readable `samples.json` the list is simply not shown.

## Interface languages

The texts of the interface are in `src/QuizTrainer/Languages/`, one file per language (`en.json`, `da.json`), built into the app. To add a language, copy `en.json` to `<code>.json` (for example `de.json`), translate the values and set `"_name"` to the language's own name; it then appears in the menu. Keep the `{0}` placeholders and the HTML tags. Keys ending in `.one` and `.other` are the singular and plural forms. A text missing from a file is shown in English, and the tests list any key that is missing or extra compared with `en.json`.

The app starts in the language given by `?lang=da` in the address, otherwise the one chosen earlier, otherwise the browser's language if there is a file for it, otherwise English. The questions themselves are in whatever language the set is written in.

## Project layout

```
QuizTrainer.slnx
src/QuizTrainer/
  Models/                  JSON shapes (QuizSetDto) and the validated runtime model (QuizSet)
  Services/
    QuizSetLoader.cs       zip/json -> QuizSet, validation, images -> data URIs
    QuizUrl.cs             ?zip= parameter and downloading a set from a web address
    SampleList.cs          Reads samples/samples.json
    Texts.cs               Interface texts in the chosen language
    QuizSession.cs         shuffling, grading, outcomes, summary (no UI, no clock)
    AppState.cs            the loaded set and current session
  Pages/                   Home (load + options), Play, Results, Format
  Components/              Pictures of a question (QuestionMedia), base class that redraws on a language change
  Languages/               en.json, da.json: the interface texts
  BuildInfo.cs             Version, build time and commit shown in the footer
  wwwroot/
    index.html             Host page, <base href>
    css/app.css            All styling
    js/quiztrainer.js      Remembers the interface language
    samples/               The sample zips served by the app, and samples.json, the list of them
    manifest.webmanifest
    icons/                 App icons and favicon, rendered from art/icon.svg
samples/                   Sample sets as plain folders + build-samples scripts
quizzes/                   More question sets to load by hand, and copies of the built-in ones
docs/quizset.schema.json   JSON schema for quiz.json
tests/QuizTrainer.Tests/   Dependency-free test runner (see below)
art/icon.svg               Source of the app icon
tools/
  make-icons.ps1           Renders the PNG icons from art/icon.svg
  make-banner.ps1          Takes the README banner (images/banner.png) from the running app
```

To rebuild the GoF and Lord of the Rings zips after editing `samples/*`, run `samples/build-samples.sh` (or `samples\build-samples.ps1` on Windows). The other sets are kept only in `src/QuizTrainer/wwwroot/samples/`.

## Running locally

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/QuizTrainer
```

Then open http://localhost:5203.

Stop the app before building it again. A running dev server keeps the list of files it started with, and after a rebuild the page can hang while loading.

## Tests

```bash
dotnet run --project tests/QuizTrainer.Tests
```

The test runner compiles the app's models, services and Razor pages and drives them with a small in-memory
Blazor renderer (no browser needed, no NuGet packages needed). It checks the loader (zip layouts, encodings,
validation messages, limits, several pictures per question), the sample list, the language files (complete, and every key the code uses exists), loading from a web address, the session engine (shuffling, grading, retry, timers) and the Home, Play and
Results pages including all timer modes, in English and Danish. `dotnet run --project tests/QuizTrainer.Tests -- snap` additionally writes static HTML renderings of the
pages (using `app.css`) into your temp folder, handy for a quick look at the styling. The exit code is 0 when every check passed.

## Publishing

Pushing to `main` runs the tests, builds the app and deploys it to GitHub Pages (<https://kreaton.github.io/QuizTrainer/>) with [`.github/workflows/deploy.yml`](.github/workflows/deploy.yml). The version is `1.0.<run number>`, set in [`Directory.Build.props`](Directory.Build.props).

Pages serves the app from `/QuizTrainer/`, so the workflow rewrites `<base href="/" />` in `index.html` to match.

## Icons and banner

Both are made with Windows PowerShell and headless Edge:

```bash
powershell -File tools/make-icons.ps1
powershell -File tools/make-banner.ps1   # with the app running on localhost:5203
```

## Changelog

See [CHANGELOG.md](https://github.com/kreaton/QuizTrainer/blob/changelog/CHANGELOG.md) for what changed in each deployed version. It is rebuilt from the commit history after every deploy (`.github/workflows/changelog.yml`).

## License & Authorship

This project is distributed under the terms of the [MIT License](LICENSE), except the photos and texts in the butterfly sample set and the photos in the tree, Harry Potter and Disney sample sets, which belong to their authors (see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).

**AI authorship note:** Most of the source code in this repository was generated with AI coding agents (Claude Code), under my direction and review. Purely AI-generated material may not be eligible for copyright protection in some jurisdictions. To the extent any part of this project is protected by copyright, it is licensed under the MIT License, and the license's warranty and liability disclaimers apply to the project as a whole.

<!-- notices:start -->
### Independent development

QuizTrainer is an independent, personal project developed by Per Hejndorf. It is not affiliated with, endorsed by or sponsored by Lepidopterologisk Forening, the Tolkien Estate, J.K. Rowling, Warner Bros., The Walt Disney Company, Microsoft or any other rights holder. Product names and logos are trademarks of their respective owners and are used only to identify the services and tools the project works with.

### Third-party notices and asset provenance

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists every third-party library, font and online service the project uses, with version, licence, source and whether it was modified. It also records where the icons, images, audio and video came from and how they are licensed.
<!-- notices:end -->
