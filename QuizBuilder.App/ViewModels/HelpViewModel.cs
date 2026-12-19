using System.Linq;
using QuizBuilder.Core;

namespace QuizBuilder.App.ViewModels;

public sealed record FeatureEntry(string Name, string Description, bool Implemented);

public sealed record WorkflowStep(int Number, string Title, string Detail);

public sealed record VersionEntry(
    string Version,
    int Build,
    string ReleaseDate,
    IReadOnlyList<string> Changes);

/// <summary>
/// One version and all the builds shipped under it, newest build first. The
/// version history groups by this so a version's header shows once and its
/// builds stack beneath, rather than repeating the version on every build.
/// </summary>
public sealed record VersionGroup(
    string Version,
    IReadOnlyList<VersionEntry> Builds);

/// <summary>
/// Help / About.
///
/// Content lives here rather than in the XAML so it stays testable and so the
/// feature list cannot silently disagree with the version it claims to
/// describe. Version values come from VersionInfo, which reads the attributes
/// build.bat stamps from version.json.
/// </summary>
public sealed class HelpViewModel : ViewModelBase
{
    public string Version => VersionInfo.Semantic;
    public int Build => VersionInfo.Build;
    public string VersionDisplay => VersionInfo.Display;
    public string RuntimeVersion => Environment.Version.ToString();

    /// <summary>
    /// Honest status per feature. Marking unbuilt things as done would make
    /// this screen a liability rather than documentation, so Implemented is
    /// tracked explicitly and the view renders the difference.
    /// </summary>
    public IReadOnlyList<FeatureEntry> Features { get; } = new[]
    {
        new FeatureEntry("Portable settings",
            "All preferences save to settings.json beside the executable. No registry, no AppData.", true),
        new FeatureEntry("Theme system",
            "Five built-in themes with contrast-checked palettes, plus a live custom theme editor.", true),
        new FeatureEntry("Navigation rail",
            "Icon and label navigation with active-state highlight and keyboard focus rings.", true),
        new FeatureEntry("Eight question types",
            "Multiple choice (single and multiple), true/false, short answer, fill-in-the-blank, matching, sequence, essay.", true),
        new FeatureEntry("Sequence questions",
            "Give a list of items in the right order; the taker drags them into place. The quiz shuffles them first so they never start correct, and marks each correctly-ordered neighbouring pair, so one item out of place does not fail the whole question.", true),
        new FeatureEntry("Quiz document model",
            "Sections, questions, point values, hints and image attachments.", true),
        new FeatureEntry(".qbx session files",
            "Save and reopen a full quiz session, images included, in a single portable file.", true),
        new FeatureEntry("Token protection",
            "GitHub tokens stored machine-bound, passphrase-encrypted, or not at all. Your choice.", true),
        new FeatureEntry("Quiz builder tab",
            "Add, rename, reorder and delete sections and questions. Drag to reorder, or use Alt+Up and Alt+Down.", true),
        new FeatureEntry("Settings tab",
            "Grading scope, question selection, randomisation, timing and default point values.", true),
        new FeatureEntry("Autosave",
            "Saves the open session back to its .qbx file on a timer you choose, once the quiz has been saved at least once.", true),
        new FeatureEntry("Preview tab",
            "Student and answer-key views of the compiled paper, honouring question selection, randomisation and timing.", true),
        new FeatureEntry("Web page export",
            "A single self-contained HTML file, student copy or answer key, printable to PDF from the browser.", true),
        new FeatureEntry("Word export",
            "A .docx you can edit, styled from the current theme, student copy or answer key.", true),
        new FeatureEntry("Question bank",
            "A reusable pool of questions saved beside the app. Use \"Save to bank\" on any question in the Quiz Builder, organise entries with a category on the Question Bank tab, then add copies into any quiz's section.", true),
        new FeatureEntry("Save & continue later",
            "While taking a quiz, click \"Save & continue later\" to stop and keep your place. The paused quiz appears on the Take tab, and resuming brings back your answers and, for a timed quiz, the time you had left.", true),
        new FeatureEntry("Question selection",
            "In Settings, choose to use every question, a set number per section, or a single total spread proportionally across sections by size. The proportional split never asks a section for more than it holds.", true),
        new FeatureEntry("Choose sections at quiz time",
            "Set the grading scope to \"choose when taken\" in Settings, and the Take tab shows a checklist of sections before you start — tick the ones to include.", true),
        new FeatureEntry("Images",
            "Add an image to any question, and to either side of a study card. Images show in the editor, Preview, when taking the quiz, on the flash cards, and in every export — HTML, the self-grading web quiz, and Word.", true),
        new FeatureEntry("Study cards",
            "Author your own front/back cards in the Study Cards tab — terms, definitions, facts that aren't quiz questions. Choose in Settings whether the Flash Cards tab draws from the quiz, your study cards, or both.", true),
        new FeatureEntry("Self-grading web quiz",
            "Export a single HTML file that marks itself in the browser — the taker answers, submits, and sees their score and mistakes, graded by the same rules the app uses. For practice and self-assessment.", true),
        new FeatureEntry("Flash cards",
            "Flip through the quiz's questions as cards — question on the front, answer on the back. Click to flip, step through the deck, or shuffle. For review; nothing is marked.", true),
        new FeatureEntry("Formatted descriptions",
            "The quiz description accepts bold, italic, bullet lists and line breaks — using a small set of safe tags. Everything else is shown as typed, so a description can never inject anything into a published page.", true),
        new FeatureEntry("Take the quiz",
            "Sit the quiz in its own window, timed and marked, with a result screen listing what you got wrong. Every attempt is kept with the quiz and is there when you reopen it.", true),
        new FeatureEntry("Spreadsheet export and import",
            "One row per question, for bulk editing. Export to .xlsx, change it in Excel, then import it back. Includes a Guide sheet explaining every column.", true),
        new FeatureEntry("PDF export",
            "Via the web page export: open it and print to PDF from the browser. No separate PDF engine, so pagination is the browser's, which handles page breaks better than a hand-rolled one would.", true),
        new FeatureEntry("GitHub publishing",
            "Connect a personal access token, publish the quiz as a web page, and turn on GitHub Pages for a link you can hand out. Publishing again updates the same page.", true),
    };

    public IReadOnlyList<WorkflowStep> Workflow { get; } = new[]
    {
        new WorkflowStep(1, "Build the quiz",
            "Start on the Quiz Builder tab. Give the exam a title, add a section, then add questions to it. Each question carries its own point value, and can take an optional hint or image. For a sequence question, list its items in the correct order — the quiz shuffles them for the taker."),
        new WorkflowStep(2, "Configure the rules",
            "On Settings, decide whether every section is graded or chosen at quiz time, how many questions to draw from each section, and whether to randomise question or answer order. Set a time limit if you want one."),
        new WorkflowStep(3, "Choose a look",
            "On Theme, pick one of the five built-in themes or edit your own colours, fonts and spacing. Reorder how sections appear in the published output. The theme applies to the app, the printed documents and the web quiz alike."),
        new WorkflowStep(4, "Check it",
            "On Preview, switch between the student view and the answer key. This reflects your Settings, so it is where randomisation and question counts get sanity-checked before anyone sits the exam."),
        new WorkflowStep(5, "Publish it",
            "On Publish, export to PDF, Word or Excel, or generate a self-contained web quiz. Save the session as a .qbx file to pick up exactly where you left off."),
        new WorkflowStep(6, "Share it",
            "On GitHub, connect an account and publish the web quiz to GitHub Pages for a live link you can hand out."),
    };

    /// <summary>
    /// Newest first. Kept in code rather than a data file so it ships inside
    /// the single-file executable with nothing else to deploy.
    /// </summary>
    public IReadOnlyList<VersionEntry> History { get; } = new[]
    {
        new VersionEntry("0.26.0", 88, "2026-12-19", new[]
        {
            "Spell check gets add-on dictionary packs (Settings → Dictionary packs). Turn on a pack — Legal & Real Estate, Math & Measurements, Medical & Science, or US Place Names — to teach the checker a whole field's vocabulary at once, so terms like escheat, estoppel, hypotenuse or Rhinebeck stop being flagged. You can also import your own word list (a plain .txt file, one word per line). Packs are off by default and layer on top of the built-in dictionary without changing it.",
        }),
        new VersionEntry("0.26.0", 87, "2026-12-11", new[]
        {
            "AI grammar review now supports two more providers (Settings → AI grammar review): GrammarBot (grammarbot.io) — enter your GrammarBot API key and it works directly; and a Custom endpoint for any OpenAI-style service, where you set the URL and key yourself. The existing Local endpoint and Claude options are unchanged, and the whole feature stays off until you choose a provider.",
        }),
        new VersionEntry("0.26.0", 86, "2026-12-11", new[]
        {
            "Spell check and AI grammar review now show the question number next to each finding (e.g. \"Q3 · Choice\"), so you can tell exactly which question an issue is in — not just which section. Study-card findings are labelled \"Card 1\", \"Card 2\", and so on.",
        }),
        new VersionEntry("0.26.0", 85, "2026-12-10", new[]
        {
            "Bank images: the same picture attached to more than one question is now reliably stored only once, even if it was added from differently-named files (e.g. the same image saved as .png on one question and .jpg on another). The app now recognises the image by its actual content, not its filename.",
        }),
        new VersionEntry("0.26.0", 84, "2026-12-09", new[]
        {
            "Performance for large quizzes: taking a quiz with hundreds of questions now stays fast and light — the sitting only builds the questions currently on screen instead of all of them at once. Resuming still jumps to where you left off. (The quiz description now stays pinned at the top while the questions scroll beneath it.)",
            "The question bank is a little quicker too: question thumbnails load once instead of being re-read while you scroll, and the list no longer re-sorts itself on every refresh.",
        }),
        new VersionEntry("0.26.0", 83, "2026-12-09", new[]
        {
            "Study mode fix: once you press \"Check answer\" on a question, that answer is now locked in — the controls grey out — so the Correct / Not-quite verdict and explanation you're shown always match what gets scored. Previously you could change the answer after checking, and the shown verdict could disagree with the final grade. Applies on both the desktop and mobile apps.",
        }),
        new VersionEntry("0.26.0", 82, "2026-12-09", new[]
        {
            "Reliability: your saved data — the question bank, attempt history, paused quizzes, study progress and streaks, and (on the mobile app) your quiz library — is now written crash-safely. If the app or device is interrupted mid-save, the previous good copy is kept and restored automatically instead of the file being lost. This closes a risk where an ill-timed crash could have emptied one of these files.",
        }),
        new VersionEntry("0.26.0", 81, "2026-12-09", new[]
        {
            "Guided tour updated to mention the latest additions: attaching images to questions and bank entries, organising the question bank by tag and difficulty, and the new printable answer-key export.",
        }),
        new VersionEntry("0.26.0", 80, "2026-12-09", new[]
        {
            "New in Publish: \"Export answer key\" produces a compact instructor sheet — every question with its correct answer and explanation, and nothing else (no option lists or answer lines). It's a self-contained web page; open it and use your browser's \"Save as PDF\" to print, the same as the quiz export.",
            "The key's question numbering and wording match the quiz exactly, so you can mark a completed sitting straight against it.",
        }),
        new VersionEntry("0.26.0", 79, "2026-12-09", new[]
        {
            "Question bank entries can now carry an image. On a question's row in the bank, use \"Add image\" to attach one (and \"Replace image\" / \"Remove image\" after), with a thumbnail shown inline. When you add that question to a quiz, its image comes along automatically.",
            "Bank images are stored once even if the same picture is on several questions, and are tidied up from disk when you remove the image or the question.",
        }),
        new VersionEntry("0.26.0", 78, "2026-12-08", new[]
        {
            "Question bank: each saved question can now carry multiple tags and a difficulty (Easy/Medium/Hard), instead of a single category. Type tags as a comma-separated list on the question's row, pick a difficulty, and filter the bank by a tag and/or a difficulty.",
            "Your existing bank carries over automatically: the old single category becomes the question's first tag the next time the bank loads. Nothing is lost.",
        }),
        new VersionEntry("0.26.0", 77, "2026-12-08", new[]
        {
            "Guided tour refreshed on both apps to cover the newest features: immediate-feedback study mode (the “Check answer” button), the “allow going back to change earlier answers” setting, and resuming a paused quiz at the first unanswered question. On the mobile player the tour will show once more for existing users so they see what's new.",
        }),
        new VersionEntry("0.26.0", 76, "2026-12-08", new[]
        {
            "Resume now drops you at the first unanswered question instead of back at question 1 — so pausing and resuming a long quiz no longer means scrolling (or tapping Next) past everything you've already answered. On the mobile player it opens on that question; on the desktop it scrolls there automatically.",
            "New setting: “Allow going back to change earlier answers” (Settings → After completion, on by default). Turn it off for first-instinct / exam-style sittings, where moving on commits your answer. On the mobile player there's a matching switch on the home screen.",
            "Going back is locked automatically while immediate feedback (study mode) is on — once you've checked a question, you can't go back and change it, so the score stays honest. The back-navigation toggle greys out while feedback is on.",
        }),
        new VersionEntry("0.26.0", 75, "2026-12-08", new[]
        {
            "Android: the app no longer makes you re-enter your name and email every time you switch away and back. Your details are remembered, so the app opens straight to your quiz library. (First launch still asks once.)",
            "Android: immediate feedback (study mode) now matches the desktop. Flip the “Immediate feedback” switch on the home screen before starting, and each question gets a “Check answer” button that shows whether you got it right, plus the explanation, before you move on.",
        }),
        new VersionEntry("0.26.0", 74, "2026-12-07", new[]
        {
            "Build fix (Android): the Android player's Analytics screen had a property-notification mistake that stopped the Android/iOS build from compiling. Fixed, so the Android build goes through. No behaviour change.",
        }),
        new VersionEntry("0.26.0", 73, "2026-12-07", new[]
        {
            "Build fix (Android): the new Study-streak screen had an XAML namespace mistake that broke the Android and iOS builds. Corrected, and the calendar was simplified to more robust building blocks. The desktop build was already fixed in the previous build; this one gets the Android build green too.",
        }),
        new VersionEntry("0.26.0", 72, "2026-12-07", new[]
        {
            "Build fix: the immediate-feedback “Check answer” code from b70 didn't compile in CI (a static method was called the wrong way), so b70 and b71 never produced a desktop build. This build fixes that — it carries everything from b70 and b71 (immediate feedback, Android analytics, study streaks, the Study-cards button fix) and actually builds.",
        }),
        new VersionEntry("0.26.0", 71, "2026-12-07", new[]
        {
            "The Android player now has an Analytics screen, matching the desktop: your progress on a quiz, accuracy by section (areas to improve), a rough time-to-pass estimate, and a one-tap “Practise wrong answers” that re-tests just the questions you've been missing. Reachable from the home screen.",
            "Android: added a Study streak screen (“Study streak” on the home screen) with your current and longest streak and a calendar of the days you studied, matching the desktop. Finishing a quiz or running a review on the phone now counts toward your streak.",
            "Android: fixed the “Study cards” button in the flash-cards Review row getting cut off — the three buttons now share the width evenly and always fit.",
        }),
        new VersionEntry("0.26.0", 70, "2026-12-07", new[]
        {
            "New study mode: immediate feedback. Turn on “Immediate feedback while taking” in Settings → After completion, and each question gets a “Check answer” button during the sitting that tells you right away whether you got it right and shows the explanation — great for learning rather than testing. It's turned off automatically for timed quizzes, where answers are only revealed at the end.",
        }),
        new VersionEntry("0.26.0", 69, "2026-12-07", new[]
        {
            "Tidied the Analytics tab: removed the placeholder timing panel. Quiz-taking isn't a speed test, so there's no per-question stopwatch — the time stat that matters, your overall time per attempt, stays under Progress.",
        }),
        new VersionEntry("0.26.0", 68, "2026-12-07", new[]
        {
            "New Analytics tab. It shows your progress on a quiz (latest / average / best, pass-fail, average time), an “Areas to improve” breakdown of accuracy by section (weakest first), and a one-click “Retake trouble areas” that takes you to practise the questions you've been getting wrong.",
            "The Analytics tab also gives a rough “time to pass” estimate — how many more attempts at your current rate of improvement, plus how much focused study on your weak areas — clearly labelled as an estimate from your attempt history.",
            "Attempts now record which section each question came from, so the per-section analytics build up over time.",
        }),
        new VersionEntry("0.26.0", 67, "2026-12-07", new[]
        {
            "Added a one-step release publisher (publish-release.ps1 / .bat) that creates a GitHub Release from version.json and uploads both the desktop app zip and the signed Android APK. Run “publish-release.bat build” to build both and publish in one go. (Developer tooling; no change to the app itself.)",
        }),
        new VersionEntry("0.26.0", 66, "2026-12-07", new[]
        {
            "Flash cards now auto-fit their text to fill the card. A short card shows large, easy-to-read text; a long one shrinks just enough to fit without being cut off. There's an “Auto-fit” toggle beside the text-size buttons — turn it off to set the size yourself with the −/+ zoom as before.",
            "The Android player's flash cards do the same: the text sizes itself to the card automatically.",
        }),
        new VersionEntry("0.26.0", 65, "2026-12-05", new[]
        {
            "Spell check now lets you type your own correction. The suggestion box is editable — pick one of the suggestions, or type the right word yourself (handy for terms the suggestions don't offer) — then click Replace. Replace now works whenever you've entered a correction, even when there were no suggestions at all.",
        }),
        new VersionEntry("0.26.0", 64, "2026-12-05", new[]
        {
            "Fixed the local Android build script (build-android.ps1/.bat) falsely reporting the MAUI workload as missing when it was installed under a different name (android / maui). It now recognises all the common workload names, falls back to checking the Android SDK pack on disk, lists what it actually found if it still can't confirm, and accepts a “skipworkload” switch to bypass the name check.",
            "Fixed the build script wrongly reporting “no compatible JDK found” even when a correct JDK 21 was installed. The probe that reads each JDK's version was being aborted by PowerShell treating java's normal start-up output as an error; it now reads the version reliably (with release-file and folder-name fallbacks). Also broadened where it looks for a JDK (Android Studio's bundled runtime, Temurin/Zulu/Corretto/Liberica, winget installs, JDK_HOME, and PATH), added a -JdkHome override (“jdk=<path>” via the .bat), and made the “can't find one” message spell out the fix.",
            "The build script now prints its own version up front and, when a .NET workload is missing (e.g. wasm-tools, which the MAUI workload pulls in even though the Android player doesn't use WebAssembly), it recognises the error and prints the exact one-line fix instead of a generic failure. The automated build was also hardened against the same missing-workload case.",
        }),
        new VersionEntry("0.26.0", 63, "2026-12-05", new[]
        {
            "The Android player now has a guided tour. On first launch it walks you through opening a quiz, taking it, studying with flash cards and spaced repetition, and reviewing your history — and you can replay it any time from the “Tour” button on the home screen.",
            "The Android app is now built into an installable APK by the automated build, so it can be put on a device straight from a build run (debug-signed, for sideloading/testing).",
        }),
        new VersionEntry("0.26.0", 62, "2026-12-05", new[]
        {
            "Study cards can now be organised into sections. Each card has a \"Section\" box; cards are grouped under section headings in the list and numbered within each section (like the question numbering). Leave the box blank to keep a card ungrouped.",
            "New \"Generate from quiz…\" button on the Study Cards tab turns your quiz questions into study cards (prompt on the front, answer on the back). You choose how to group them: keep the quiz's own sections, put them all in one section you name, or use no sections. Generated cards are added to any you've already made, never replacing them.",
        }),
        new VersionEntry("0.26.0", 61, "2026-12-05", new[]
        {
            "Fixed: text typed into a question's \"Answer explanation\" could disappear if you clicked another question before clicking away from the box first. It now saves as you type, like the question text does. (The same fix already covered Hint.)",
            "Answer explanations now travel with the quiz everywhere a quiz is taken and reviewed. They're saved into each completed attempt, so reopening a past result on the Android player shows the explanation under each question. And the exported self-grading web page now shows explanations on its results screen too, honouring the same Settings toggle.",
            "Guided tour refreshed to mention the newer features (answer explanations, special characters, wrong-answer practice, per-quiz statistics, study streaks, and the spreadsheet import template).",
        }),
        new VersionEntry("0.26.0", 60, "2026-12-05", new[]
        {
            "Answer explanations. Each question now has an optional \"Answer explanation\" field in the Quiz Builder (next to Hint), where you can say why the answer is correct. When the taker finishes the quiz, the explanation is shown under that question. Questions you leave blank show nothing, so you only need to add explanations where they help — and types where an explanation doesn't fit (like Essay) can just be left empty.",
            "There's a toggle for it in Settings → After completion (\"Show answer explanations when the quiz is completed\"), on by default. Turn it off to hide all explanations without deleting them.",
        }),
        new VersionEntry("0.26.0", 59, "2026-12-05", new[]
        {
            "The question-count badge on a selected section is now readable. When a section is selected its row inverts to the theme's primary colour; the count pill now inverts with it (light pill, primary-colour number) instead of disappearing into the dark row.",
            "Added a \"Reset to default symbols\" button in Settings → Special characters. It restores the built-in palette and shortcuts and clears your custom ones — handy if you removed a default by accident. (Your added symbols stay unless you reset; the reset only affects symbols, not the auto-replace on/off setting.)",
        }),
        new VersionEntry("0.26.0", 58, "2026-12-05", new[]
        {
            "Special characters are now easy to add while writing a quiz. Symbols like ®, ™ and © are inserted as the real character at their correct code point, so they no longer turn into the wrong glyph when copied in from Charmap, and they display properly even in a theme whose font doesn't include them.",
            "Type a shortcut and it becomes the symbol automatically: (R)→®, (C)→©, (TM)→™, -->→→, ...→…, and more. There's also an \"Insert symbol\" palette (the Ω button above the editor) for everything else.",
            "A new Special characters section in Settings lets you turn auto-replace on or off, add your own symbols to the palette, remove ones you don't use, and define your own shortcut → symbol pairs. Your changes are stored as additions and removals on top of the built-in defaults, so new defaults still reach you and older settings files keep working.",
        }),
        new VersionEntry("0.26.0", 57, "2026-12-05", new[]
        {
            "Quiz Builder tab polish: the selected section and selected question are now highlighted in the theme's primary colour with inverse text, so the current row is obvious at a glance. When the list isn't the active pane the same highlight stays but dims, so you can still tell what's selected without it competing for attention.",
            "Each question now shows its number before the text (1., 2., 3., …) in the Questions list. The number reflects the live position and updates when you reorder, so you can tick the matching answer from a printed or on-screen source without counting rows.",
        }),
        new VersionEntry("0.26.0", 56, "2026-12-02", new[]
        {
            "Fixed a crash that stopped the app from starting at all: the Review tab referenced a text style it didn't define, which made the whole app fail to open with no window and no error. The style is now defined where it's used. If an unexpected startup error ever happens again, the app now writes the details to a crash.log next to the program and shows them, instead of closing silently.",
        }),
        new VersionEntry("0.26.0", 55, "2026-12-02", new[]
        {
            "Hardening and polish from a full code review. Saving a quiz, your settings, and your study history is now fully crash-safe: an interrupted save (a pulled USB stick, a power cut) can never leave you with a missing or half-written file — the previous version is always preserved until the new one is safely in place.",
            "Opening a quiz or importing a spreadsheet is now protected against malformed or malicious files that try to expand to an enormous size; such files are refused cleanly instead of overwhelming the app.",
            "Short-answer marking is a little more forgiving in ways that only ever help a correct answer: accents typed differently (\"café\") and extra spaces between words no longer cause a right answer to be marked wrong. Case sensitivity still works exactly as the question's author set it.",
            "Fixed a matching question that could be impossible to score 100% on if a pair was left with a blank right-hand value; such pairs are no longer counted against you.",
        }),
        new VersionEntry("0.26.0", 54, "2026-10-12", new[]
        {
            "New: study streaks and a review calendar on the Review tab. A panel shows your current and longest streak and a month heatmap shaded by how much you studied each day, with today ringed. A day counts whenever you review cards OR sit a quiz, so showing up in any form keeps the streak alive. Studying late in the evening still lands on the right day, and a streak you kept yesterday isn't marked broken just because today isn't over yet.",
        }),
        new VersionEntry("0.26.0", 53, "2026-10-12", new[]
        {
            "New: \"Practice wrong answers\" on the Take tab. It builds a sitting from just the questions you most recently got wrong on this quiz, marked and recorded like any other attempt — so getting one right drops it from the set next time. The button shows how many are waiting, and is greyed out when you've cleared them all.",
            "New: a Statistics panel on the Take tab. Once you've sat a quiz, it shows your average, best and most-recent scores, average time, pass/fail tally, and your hardest questions ranked by how often you miss them. Essay questions aren't counted, since they aren't auto-marked.",
        }),
        new VersionEntry("0.26.0", 52, "2026-10-12", new[]
        {
            "Test fix for b50: one existing test still expected the old \"not a valid .xlsx\" wording for a junk file, but since importing now also accepts CSV, a non-Excel file is read as CSV and fails with a clearer message pointing to the import template. Updated the test to match. No change to the app itself.",
        }),
        new VersionEntry("0.26.0", 51, "2026-10-12", new[]
        {
            "Build fix for b50: a test file was missing a namespace import, so the test project wouldn't compile. Corrected. No change to the app itself.",
        }),
        new VersionEntry("0.26.0", 50, "2026-10-12", new[]
        {
            "New: a \"Download import template\" button on the Publish tab. It saves a ready-to-edit file — as Excel (.xlsx) or CSV — laid out exactly the way the importer expects, so you can see the required format at a glance. The template is pre-filled: a worked \"Example questions\" section showing one of each question type, followed by your current quiz's questions as a real example. Fill in your own rows, delete the example section, and import it back.",
            "Importing now accepts CSV files as well as Excel. A CSV opens in any spreadsheet (or a plain text editor) and imports back through the same rules as an .xlsx — with proper handling of answers that contain commas or quotes, so nothing gets split by accident.",
        }),
        new VersionEntry("0.26.0", 49, "2026-10-10", new[]
        {
            "Build-pipeline housekeeping: the automated iOS compile check now reports on its own without being able to fail the whole build. It runs on a shared Apple machine whose toolchain occasionally gets ahead of what the iOS build needs — a situation outside this project — and that should no longer block the desktop and Android results. No change to the app itself.",
        }),
        new VersionEntry("0.26.0", 48, "2026-10-10", new[]
        {
            "Build fix for b47: the crash-recovery code referenced a file-path helper without the right namespace in scope, so the desktop app wouldn't compile. Corrected. No change to how crash recovery behaves.",
        }),
        new VersionEntry("0.26.0", 47, "2026-10-10", new[]
        {
            "Crash recovery. If Quiz Builder is closed unexpectedly — a crash, a power loss, a force-quit — while you have unsaved changes, it now offers to bring that work back the next time you open it. A recovery snapshot is kept quietly while you have unsaved edits (including a brand-new quiz you haven't saved to a file yet) and is deleted the moment you save or close normally, so it only ever has something to restore after an unclean shutdown. On the next launch you'll be asked whether to restore or discard it. This works alongside autosave, not instead of it: autosave writes to your real file when the quiz has one, while crash recovery also covers the window before a quiz has ever been saved.",
        }),
        new VersionEntry("0.26.0", 46, "2026-10-09", new[]
        {
            "New guided onboarding. The first time you open the app, a short tour walks you through building a quiz, setting it up, previewing and taking it, the study tools, and sharing — seven steps you can move through with the arrow keys or skip with Esc. A ❔ legend button (top of the sidebar) explains the icons, small ⓘ markers beside key headers give a one-line explanation on hover, and you can replay the tour any time from the Help tab. All of it can be turned off under Settings → Help & onboarding; replay still works when it's off. Turned on by default for new users; nothing is sent anywhere.",
        }),
        new VersionEntry("0.26.0", 45, "2026-08-09", new[]
        {
            "Corrected the dates shown next to earlier builds in this version history — several had been stamped with the wrong day. They now reflect when each build was actually made.",
        }),
        new VersionEntry("0.26.0", 44, "2026-08-09", new[]
        {
            "iOS groundwork for the mobile player. The project can now target iPhone and iPad alongside Android, sharing all the same screens, grading, and .qbx handling — an iOS build behaves the same as Android, just with native iOS controls and styling. Because Apple only allows iOS builds on a Mac, the iOS target activates automatically when building on macOS and stays out of the way on Windows, so the Android build is completely unchanged. A new macOS build check was added to CI so the iOS code is verified to compile on every push. Also a small tidy-up: the mobile Flash cards screen's title now matches its button.",
        }),
        new VersionEntry("0.26.0", 43, "2026-08-07", new[]
        {
            "Clearer wording around study cards vs. spaced repetition. When you open Review (or Spaced repetition on mobile) for a quiz with no study cards, it now says so plainly — \"No study cards yet\", with a nudge to add some in the Study Cards tab — instead of the ambiguous \"nothing to review\", which looked like a glitch. When cards exist but none are due, it now says \"All caught up\". On mobile, the \"Review as study cards\" button is renamed \"Flash cards\" so it no longer sounds like the spaced-repetition Review. No behaviour changed — just labels and empty-state messages.",
        }),
        new VersionEntry("0.26.0", 42, "2026-08-06", new[]
        {
            "Spaced repetition now works on the Android player too, from a new \"Spaced repetition\" button on the home screen. It shows the cards that are due, one at a time — tap to reveal the answer, then grade it (Again/Hard/Good/Easy). It uses exactly the same scheduling as the desktop, so a card graded on your phone comes back at the same time it would on the computer, and your progress is stored privately in the app. This completes spaced repetition across desktop and mobile.",
        }),
        new VersionEntry("0.26.0", 41, "2026-08-06", new[]
        {
            "Spaced repetition comes to the desktop: a new Review tab. It shows the cards the schedule says are due, one at a time — click to reveal the answer, then grade how well you knew it (Again, Hard, Good, Easy). Your grade sets when the card returns: miss it and it's back tomorrow, find it easy and it won't reappear for a good while. When you've cleared the due cards, it says you're done for today. Progress is saved privately on your device, so it never travels with a shared quiz.",
        }),
        new VersionEntry("0.26.0", 40, "2026-08-06", new[]
        {
            "Version history now groups builds under one version heading instead of repeating the version on every entry. Each version shows once as a card, with its builds stacked inside (newest first), each build showing its number and date above its notes. Presentation only — the underlying changelog is unchanged.",
        }),
        new VersionEntry("0.26.0", 39, "2026-08-06", new[]
        {
            "Groundwork for spaced repetition — the study feature that shows you cards just as you're about to forget them. This build adds the engine (the proven SM-2 algorithm, the same approach Anki uses): cards you find easy come back after longer and longer gaps, while ones you miss return the next day. Your review progress is saved privately on your device, separate from the quiz file, so sharing a quiz never carries your personal history and never changes the shared file. No visible change yet — the study screens that use this arrive next. All of it is covered by tests.",
        }),
        new VersionEntry("0.26.0", 38, "2026-08-05", new[]
        {
            "The Android player now shows Numeric and Dropdown questions when taking a quiz — a numeric question gets a number pad and its unit, a dropdown gets a picker. This was the last place these two types weren't yet handled. With it, numeric and dropdown questions work everywhere: authoring and taking on the desktop, all four export formats, and now the mobile player. (Reviewing past attempts already showed them correctly.)",
        }),
        new VersionEntry("0.26.0", 37, "2026-08-05", new[]
        {
            "Test fix for b36: one of the new web-export tests looked for a numeric unit's raw character (m/s²) in the page, but the exporter correctly HTML-encodes units for safety, so the raw character isn't there. The web export itself was fine — this was the test making a wrong assumption. Switched that test to a plain unit and added a dedicated test proving units with special characters are safely encoded. No product code changed.",
        }),
        new VersionEntry("0.26.0", 36, "2026-08-05", new[]
        {
            "The interactive web export now handles Numeric and Dropdown questions — the last export surface. A dropdown becomes a real dropdown in the exported page; a numeric question gets a number box with its unit. Both are graded live in the browser exactly as they are on the desktop: the numeric grader uses a strict number check (so a stray '3.14abc' is marked wrong, not silently accepted as 3.14) and the same tolerance rule, verified against the desktop grader case-for-case. With this, numeric and dropdown questions work everywhere except the Android player — authoring, taking, grading, and all four exports (Word, HTML, Excel, and interactive web).",
        }),
        new VersionEntry("0.26.0", 35, "2026-08-05", new[]
        {
            "Fix for the b34 Excel round-trip: numeric and dropdown questions were being written to the spreadsheet's Type column as 'Essay', so they came back as essays on import. The exporter had a separate type-label list that hadn't been updated for the two new types. Fixed — they now export with the correct Type and round-trip properly. Word and HTML exports were unaffected.",
        }),
        new VersionEntry("0.26.0", 34, "2026-08-05", new[]
        {
            "Exporters now handle the Numeric and Dropdown question types. Word, HTML, and Excel exports render both types and show their answers in the answer key. Excel is a full round-trip: a numeric question stores its correct value, tolerance, and unit; a dropdown stores its options and correct choice — and both import back correctly, with the Guide sheet explaining the format. The interactive web export handles them in a follow-on update. Combined with the desktop authoring from before, numeric and dropdown questions now work across authoring, taking, grading, and document export.",
        }),
        new VersionEntry("0.26.0", 33, "2026-08-04", new[]
        {
            "Test fix: b32 added the Numeric and Dropdown question types, which correctly tripped a guard test that pinned Sequence as the last item in the question-kind list. All the new feature code and its own tests passed (700 of 701) — this was just the guard doing its job. Updated it to a sturdier form that pins the saved numeric value of every question kind (so existing files can never be silently renumbered) and confirms new kinds are appended. No product code changed.",
        }),
        new VersionEntry("0.26.0", 32, "2026-08-04", new[]
        {
            "Two new question types — Numeric and Dropdown (desktop authoring + taking; mobile and exporters to follow). Numeric accepts a typed number, correct when it's within an optional tolerance of the target (0 tolerance means exact); an optional unit label can be shown. Dropdown is a single-answer question presented as a dropdown instead of radio buttons — handy for long option lists — and is graded exactly like single-choice. Both are available in the 'add question' menu, the editor, preview, and when taking a quiz on the desktop. The .qbx format is now version 3; version-2 files still open. Note: exporting these two types to Word/Excel/HTML and taking them on the Android player arrive in the next update — a quiz using them opens and grades correctly everywhere, but those two surfaces don't render them yet.",
        }),
        new VersionEntry("0.26.0", 31, "2026-08-03", new[]
        {
            "AI grammar review — Claude support (completes the feature): you can now choose Claude as the AI grammar provider, not just a local endpoint. Select it in Settings, save your API key (stored encrypted on this machine), and the 'AI grammar check' button uses Claude. Whichever provider you pick in Settings is the one that runs — switch any time. Everything else works the same: pick a scope, review before/after suggestions, accept or reject, undo with Ctrl+Z. This completes the opt-in AI grammar review; the offline spell-checker remains the default and is unaffected.",
        }),
        new VersionEntry("0.26.0", 30, "2026-08-03", new[]
        {
            "AI grammar review — now runnable (phase 3 of 3): an 'AI grammar check' button sits next to 'Check spelling' on both the Quiz Builder and Study Cards tabs. It opens a dialog where you pick a scope — a section, the study cards, or the whole quiz — and run the check. Each suggestion is shown as a clear before → after with a short reason; Accept applies it (and Ctrl+Z undoes it), Reject dismisses it, and 'Accept all' applies every remaining one at once. The check runs against the provider you set up in Settings (a local endpoint works fully offline); it's cancellable, and any problem (nothing configured, unreachable, a bad reply) shows a plain message instead of failing silently. Description text is checked with its formatting tags removed, as elsewhere. This completes the local-endpoint AI grammar feature; Claude support is a small follow-on.",
        }),
        new VersionEntry("0.26.0", 29, "2026-08-03", new[]
        {
            "AI grammar review — engine + local provider (phase 2 of 3): built the machinery that turns quiz text into an AI grammar check and the reply back into concrete suggestions. Starts with a local/self-hosted endpoint (OpenAI-compatible, e.g. Ollama) so it works fully offline with no cloud account. The shared engine builds the prompt from HTML-stripped field text and parses the model's reply robustly — it copes with JSON wrapped in prose or code fences, ignores malformed output gracefully, and drops any suggestion whose text can't be found in your quiz (so a model can't rewrite something that isn't there). There's still no button to run it — that arrives in the final phase. Claude support comes right after the local endpoint. The offline spell-checker is unchanged.",
        }),
        new VersionEntry("0.26.0", 28, "2026-08-03", new[]
        {
            "Test-build fix: two xUnit issues in the b27 test code broke the core-tests build — a wrong assertion name (Assert.NotContains instead of Assert.DoesNotContain) and a Where-clause before Assert.Single (the analyzer wants the filtering overload). Both corrected; no product code changed. The b27 AI-review settings feature is otherwise intact.",
        }),
        new VersionEntry("0.26.0", 27, "2026-08-02", new[]
        {
            "AI grammar review — setup (phase 1 of 3): Settings gains an 'AI grammar review (optional)' section to configure an opt-in AI pass that will check grammar and phrasing. It is Off by default — nothing runs and no quiz text leaves your device unless you turn it on. You can choose a provider (Off; a local/self-hosted endpoint that keeps content on your machine; or Claude), set an endpoint URL or model, and store an API key that is encrypted on this machine (Windows DPAPI, machine-bound). This build only sets it up — actually running a check (scoped to a section, the study cards, or the whole quiz) arrives in a later update. The offline spell-checker is unchanged and always available.",
        }),
        new VersionEntry("0.26.0", 26, "2026-08-02", new[]
        {
            "Spelling dictionary management: the spell-check dialog's 'Ignore' button is now labelled 'Add to dictionary' — it already removed every occurrence of the word and remembered it for future checks, and the new label makes that clear. Settings gains a 'Spelling dictionary' section where you can see every word you've added, add new domain terms by hand (e.g. licensure, subagent), and remove any word to start flagging it again. This makes it easy to teach the checker your field's vocabulary instead of clicking past the same correct terms repeatedly.",
        }),
        new VersionEntry("0.26.0", 25, "2026-08-02", new[]
        {
            "Spell-check improvements: (1) a 'Check spelling' button now also lives on the Study Cards tab (it runs the same whole-quiz review, which already includes card text). (2) Fixed the quiz description being spell-checked with its formatting tags intact — the checker was flagging tag names like 'strong', 'br', 'ul', and 'li' as misspellings. The description is now checked as the reader-visible text (tags stripped via the same parser the app uses to render it), so only real words are flagged. Description findings are shown for review and can be ignored, but are not auto-replaceable (their positions refer to the stripped text, so an in-place fix could damage the markup).",
        }),
        new VersionEntry("0.26.0", 24, "2026-08-02", new[]
        {
            "Cleanup: removed a nullable-dictionary-key warning (CS8714) in the spell-check grouping by using a non-nullable sentinel key for the quiz-level group instead of null. No behaviour change; the build is now warning-clean. (b23 was the first fully green build of the spell-check feature: 634 tests pass and the single-file exe publishes.)",
        }),
        new VersionEntry("0.26.0", 23, "2026-08-02", new[]
        {
            "Build fix: the spell-check dialog's empty-state text set its Style both as an attribute and as a child element, which WPF rejects (MC3024). Folded into a single style. Caught by the app-build CI job; no behaviour change",
        }),
        new VersionEntry("0.26.0", 22, "2026-08-02", new[]
        {
            "Spell-check UI: a 'Check spelling' button on the Quiz Builder toolbar opens a review dialog that scans every field on the quiz and lists possible misspellings grouped by section (plus a quiz-level group for the title, description, and study cards). Each finding shows the word in context with a suggestion picker; Replace applies the fix through undo and dirty-tracking (Ctrl+Z reverts it), and Ignore adds the word to your custom dictionary so it is never flagged again. The dictionary is offline and portable — no cloud, no account. The review re-runs after every fix so offsets and grouping stay correct. (An opt-in AI grammar pass is the planned next step.)",
        }),
        new VersionEntry("0.26.0", 21, "2026-08-02", new[]
        {
            "Build fix: restored the b19 changelog entry's VersionEntry(...) constructor in HelpViewModel, which a prior edit had dropped, leaving a bare object-initializer block that broke the App compile (CS1003). Caught by the app-build CI job (core-tests and android-build were unaffected). No behaviour change; the b20 spell-check engine is otherwise intact",
        }),
        new VersionEntry("0.26.0", 20, "2026-08-01", new[]
        {
            "Spell-check engine (offline): added the provider layer for the desktop spell-checker. Core gains ISpellDictionary (the seam), ITextReviewProvider, and SpellReviewEngine — the pure, tested pipeline that tokenizes each authored field, skips things that must never be flagged ({{n}} blank tokens, numbers, alphanumerics like mp3, URLs, emails, short ALL-CAPS acronyms), honours the user's ignore-list (case/space-insensitive, matching the taker-email normalization), and de-dupes repeats into one issue carrying every occurrence. App gains HunspellDictionary (WeCantSpell.Hunspell, pure-managed, en_US SCOWL dictionary embedded as a resource — MIT/BSD licensed), a SpellIgnoreListStore that persists the custom dictionary via settings.json/Extra (no .qbx change), and OfflineSpellProvider tying them together. Logic proved in tools/port/spell_review_port.py first (it caught a real 'mp3'->'mp' tokenization bug); pinned by SpellReviewEngineTests. Core stays at 2 package refs; the review UI (a by-section 'Check spelling' panel) and the opt-in AI grammar pass come next",
        }),
        new VersionEntry("0.26.0", 19, "2026-08-01", new[]
        {
            "Spell/grammar review (groundwork): added DocumentTextInventory to Core — a pure, WPF-free walk that yields every authored, user-facing text field on a quiz (titles, prompts, hints, choices, accepted answers, blanks, match pairs, distractors, sequence items, rubric notes, study cards) as an addressable read/write TextField, grouped by section. This is the shared source of truth for the coming offline spell-checker and an opt-in AI grammar pass. Design was proved in tools/port/text_inventory_port.py before the C# was written; pinned by DocumentTextInventoryTests (coverage, no-machinery-leak, round-trip). Core stays at 2 package references; no .qbx change; the Android player is untouched",
        }),
        new VersionEntry("0.25.0", 1, "2026-07-24", new[]
        {
            "New Sequence question type: the taker drags items into the correct order",
            "Add and arrange items in the editor, with move up and down; the quiz shuffles them so they never start in the right order",
            "Partial credit for each correctly-ordered neighbouring pair, so one misplaced item does not cost the whole question",
            "Works everywhere: preview, the printed and Word papers, the self-marking web quiz, and Excel import and export",
            "Session files are now format version 2; a sequence-bearing quiz will not open in an older build",
        }),
        new VersionEntry("0.24.1", 1, "2026-07-24", new[]
        {
            "Adding or removing an image on a question or study card can now be undone, like every other structural change",
            "Undoing an image does not discard it: redo brings it straight back",
        }),
        new VersionEntry("0.24.0", 1, "2026-07-24", new[]
        {
            "Flash cards now fill the space available and grow when the window is maximised, instead of staying a fixed size",
            "Card text size can be adjusted from the buttons below the card, from 75% up to 250%",
            "The chosen size is remembered between sessions and scales with your theme rather than overriding it",
        }),
        new VersionEntry("0.23.1", 1, "2026-07-24", new[]
        {
            "Fixed: deleting a section left the question editor showing on the right, still displaying the deleted question",
            "The editor panel now clears whenever the selected question goes away, however it went",
        }),
        new VersionEntry("0.23.0", 1, "2026-07-24", new[]
        {
            "Groundwork for a new Sequence question type, where the taker arranges items into the correct order",
            "Scoring gives partial credit for each correctly-ordered neighbouring pair, so one misplaced item does not cost the whole question",
            "Not yet available to add to a quiz: the editor and quiz-taking screens for it are still to come",
        }),
        new VersionEntry("0.22.1", 1, "2026-07-23", new[]
        {
            "Fixed: redoing the deletion of a section left its questions listed under no section at all",
            "The question list is now rebuilt whenever the document is replaced, including when the last section goes",
        }),
        new VersionEntry("0.22.0", 1, "2026-07-23", new[]
        {
            "Undo and redo for structural changes: adding, deleting, reordering and renaming sections, questions and study cards (Ctrl+Z / Ctrl+Y)",
            "Deleting a section that still holds questions now asks first, and names what would be lost",
            "Empty sections still delete without a prompt",
            "Settings: choose how many undo steps to keep (default 15, 0 turns undo off)",
            "Typing inside a question is left to the text box's own undo, so Ctrl+Z there behaves as it always did",
        }),
        new VersionEntry("0.21.0", 1, "2026-07-22", new[]
        {
            "Dragging a question or a section now shows a line marking exactly where it will land",
            "Fixed an off-by-one when dragging a row downwards: it previously landed one place short of where it was dropped",
            "The indicator clears correctly when a drag is cancelled with Escape or released outside the list",
        }),
        new VersionEntry("0.20.2", 1, "2026-07-22", new[]
        {
            "Fixed: dragging a section to reorder it did nothing. Section rows now have a grip handle on the left -- drag that to reorder",
            "Renaming a section by clicking its title is unaffected; the grip keeps the two gestures separate",
            "The up/down arrows still work as before",
        }),
        new VersionEntry("0.20.1", 1, "2026-07-20", new[]
        {
            "Sections could be reordered with the up/down arrows (drag-to-reorder shipped but did not work -- fixed in 0.20.2)",
        }),
        new VersionEntry("0.20.0", 1, "2026-07-20", new[]
        {
            "Question bank: save questions to a reusable pool and add copies into any quiz",
            "Organise bank questions by category and filter the list",
        }),
        new VersionEntry("0.19.1", 1, "2026-07-19", new[]
        {
            "Internal tidy-up: removed an unused navigation interface (no functional change)",
        }),
        new VersionEntry("0.19.0", 2, "2026-07-19", new[]
        {
            "Fixed: a build error from the resumed paper missing its pass-mark fields",
        }),
        new VersionEntry("0.19.0", 1, "2026-07-19", new[]
        {
            "Save a quiz partway through and resume it later, with answers and remaining time intact",
            "Paused quizzes are listed on the Take tab, where they can be resumed or discarded",
        }),
        new VersionEntry("0.18.0", 1, "2026-07-19", new[]
        {
            "Question selection: set a number per section, or a total spread proportionally across sections",
            "The per-section count editor is now built out; both modes take a random draw each sitting",
        }),
        new VersionEntry("0.17.0", 3, "2026-07-19", new[]
        {
            "Cleaned up a test-only analyzer warning (no behaviour change)",
        }),
        new VersionEntry("0.17.0", 2, "2026-07-19", new[]
        {
            "Fixed: a test build error from the compiler's new optional section-filter parameter",
        }),
        new VersionEntry("0.17.0", 1, "2026-07-19", new[]
        {
            "\"Choose sections when the quiz is taken\" now works: pick which sections to include before starting",
        }),
        new VersionEntry("0.16.0", 1, "2026-07-19", new[]
        {
            "The self-grading web quiz now honours the time limit: it counts down and auto-submits, matching the app",
        }),
        new VersionEntry("0.15.0", 3, "2026-07-18", new[]
        {
            "Fixed: image dimension reader rejected small JPEGs due to an over-strict length check",
        }),
        new VersionEntry("0.15.0", 2, "2026-07-18", new[]
        {
            "Fixed: a build error from a helper method accidentally removed while adding image support",
        }),
        new VersionEntry("0.15.0", 1, "2026-07-18", new[]
        {
            "Word (.docx) export now embeds question images",
            "Images are sized to fit the page and stored once even if reused across questions",
        }),
        new VersionEntry("0.14.0", 2, "2026-07-18", new[]
        {
            "Fixed: two nullability warnings from the image resolver's method signature",
        }),
        new VersionEntry("0.14.0", 1, "2026-07-18", new[]
        {
            "Add images to questions and to study cards (front and back)",
            "Images appear in the editor, Preview, the Take window, flash cards, and the HTML and web exports",
            "Images are stored once each and travel inside the .qbx; Word export support is coming next",
        }),
        new VersionEntry("0.13.0", 1, "2026-07-18", new[]
        {
            "New Study Cards tab: write your own front/back cards for the flash cards",
            "Settings: choose the flash card source — quiz questions, study cards, or both",
            "Study cards are saved in the .qbx alongside the quiz",
        }),
        new VersionEntry("0.12.0", 1, "2026-07-17", new[]
        {
            "New Publish option: export a self-grading quiz as a web page",
            "The page marks itself in the browser using the same rules as the in-app quiz — verified to agree on every question type",
            "Shows the score, the questions you got wrong, and any essays to review",
        }),
        new VersionEntry("0.11.0", 1, "2026-07-17", new[]
        {
            "New Flash Cards tab: flip through questions and answers, step through the deck, shuffle",
            "Essay cards show the rubric if there is one, or note that the answer is open",
        }),
        new VersionEntry("0.10.0", 2, "2026-07-17", new[]
        {
            "Fixed: plain-text description conversion used a platform-specific line ending",
            "Quiz descriptions now support bold, italic, bullet lists and line breaks",
            "Fixed: the HTML export collapsed line breaks in the description into one paragraph",
            "Formatting uses a safe tag list; anything else is shown as typed and cannot inject into a published page",
        }),
        new VersionEntry("0.9.0", 2, "2026-07-17", new[]
        {
            "Fixed: the results panel was drawing on top of the questions before the quiz was submitted",
            "New Take tab: sit the quiz in a separate window, timed and marked",
            "Results screen shows your score, what you got wrong, and the right answers",
            "Attempt history is kept per quiz and is there when you reopen it",
            "Essay questions are listed for your review and left out of the automatic score, rather than counted as zero",
            "The timer uses a monotonic clock, so a daylight-saving change cannot end an exam early",
        }),
        new VersionEntry("0.8.1", 1, "2026-07-17", new[]
        {
            "Fixed: building a new version no longer wipes your settings, saved quizzes, GitHub token or custom theme",
            "The custom theme editor now has Save and Discard, so you can experiment without committing",
            "Choosing a theme still saves straight away -- only edits to the custom theme wait for Save",
        }),
        new VersionEntry("0.8.0", 1, "2026-07-17", new[]
        {
            "GitHub tab: publish the quiz to GitHub Pages and get a shareable link",
            "Tokens are checked before they are stored, and encrypted using the mode set on Settings",
            "No git client needed -- it uses GitHub's web API, so nothing extra to install",
            "Publishing twice updates the same page instead of failing",
        }),
        new VersionEntry("0.7.0", 1, "2026-07-17", new[]
        {
            "Fixed typing lag in the question editors -- the Preview and Publish tabs were rebuilding on every keystroke while hidden",
            "Publish tab: export the quiz as a spreadsheet, one row per question",
            "Import questions back from a spreadsheet, so a quiz can be bulk-edited in Excel",
            "Every repeated field gets its own column, so answers containing \"/\" or \",\" survive the round trip",
            "Import reads files Excel itself writes, and reports any row it could not use rather than dropping it quietly",
            "No spreadsheet library needed -- the .xlsx is written and read directly",
        }),
        new VersionEntry("0.6.0", 2, "2026-07-16", new[]
        {
            "Fixed a test that could never pass, in the Word export's control-character handling",
            "Publish tab: export the quiz as an editable Word document",
            "Word styling comes from the current theme, so it matches the preview",
            "No document library needed -- the .docx is written directly, so it could be verified",
        }),
        new VersionEntry("0.5.0", 2, "2026-07-16", new[]
        {
            "Fixed: a custom theme font could put junk in the exported page's stylesheet",
            "Publish tab: export the quiz as a single self-contained web page",
            "Student copy or answer key, with print rules that keep each question on one page",
            "PDF via the browser's own print engine, so no bundled PDF library",
        }),
        new VersionEntry("0.4.0", 3, "2026-07-16", new[]
        {
            "The pass mark can now count questions or points -- they differ on a weighted paper",
            "Question-based passing counts a question correct at half its points or better",
            "Settings: a pass mark, as a percentage of the paper's points",
            "The preview shows the pass mark against the paper's actual total",
            "Fixed: Reshuffle now says why it is unavailable instead of doing nothing",
            "Preview tab: see the paper as a student would, or with the answer key",
            "Question selection and randomisation from Settings are applied to the preview",
            "Reshuffle draws a new random paper; the same paper is kept when switching views",
            "Matching questions shuffle their right-hand column and include distractors",
        }),
        new VersionEntry("0.3.0", 5, "2026-07-16", new[]
        {
            "Fixed: opening a saved quiz showed the section but none of its questions",
            "Editable fields (title, description, section name) now show a pencil",
            "Quizzes now have an optional description, shown under the title",
            "Fixed: the quiz title, section names and question editors could not be typed into",
            "Section names are now editable in place",
            "Fixed: adding an option no longer clears the selected question",
        }),
        new VersionEntry("0.3.0", 1, "2026-07-16", new[]
        {
            "Quiz Builder tab: sections, questions and all eight question types",
            "Drag to reorder questions, or Alt+Up and Alt+Down for the same without a mouse",
            "Save, Save As and Open for .qbx session files",
            "Inline validation showing what each question still needs, without blocking",
            "Fill-in-the-blank keeps answers bound to their token when the text is edited",
            "Autosave now activates once a quiz has been saved",
        }),
        new VersionEntry("0.2.0", 2, "2026-07-16", new[]
        {
            "Autosave setting: save the session to its .qbx file every 1 to 60 minutes",
            "Theme tab: pick any of the five built-in themes, applied live",
            "Custom theme editor: colours, font, corner radius and spacing",
            "Settings tab: grading scope, question selection, randomisation, timing",
            "Default point values per question type, with a reset",
            "GitHub token storage mode is now user-selectable, with a warning before it clears a saved token",
        }),
        new VersionEntry("0.1.0", 1, "2026-07-15", new[]
        {
            "Application shell: navigation rail, theming, Help/About",
            "Five built-in themes, every palette verified against WCAG AA contrast",
            "Portable settings.json written atomically beside the executable",
            ".qbx session format: ZIP container with content-hashed images and orphan collection",
            "GitHub token protection with a user-selectable mode (machine-bound, passphrase or none)",
            "Eight question types with polymorphic serialisation",
            "Version-stamped build output and single-file portable publish",
        }),
    };

    /// <summary>
    /// <see cref="History"/> grouped by version for display: each version appears
    /// once with its builds nested (newest build first, matching History's order).
    /// Grouping here keeps the flat History as the single source of truth — build
    /// entries are still added there — while the UI shows them grouped.
    /// </summary>
    public IReadOnlyList<VersionGroup> GroupedHistory =>
        History
            .GroupBy(entry => entry.Version)
            .Select(group => new VersionGroup(group.Key, group.ToList()))
            .ToList();
}
