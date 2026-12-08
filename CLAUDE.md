# QuizBuilder — working rules

QuizBuilder is a Windows WPF quiz-authoring app (`QuizBuilder.App`) plus a read-only
MAUI Android player (`QuizBuilder.Player`), sharing `QuizBuilder.Core`. Mobile is
take-only; all authoring is desktop.

**Read `HANDOFF.md` first** — it's the running log of what shipped, current build
number, and per-build detail. This file is the durable discipline; HANDOFF is history.

## Projects & targets
- `QuizBuilder.Core` — platform-neutral, multi-targeted `net8.0;net10.0`. All
  risk-bearing logic lives here, WPF-free.
- `QuizBuilder.App` — WPF, `net8.0-windows`, hand-rolled MVVM (`ViewModelBase`/`RelayCommand`).
- `QuizBuilder.Player` — MAUI, `net10.0-android` (+ `net10.0-ios` on macOS only),
  CommunityToolkit.Mvvm.
- `QuizBuilder.Tests` — xUnit, runs against Core.

## The loop (every build)
1. Risk-bearing logic: prove it in `tools/port/<name>.py` FIRST, then translate to C#.
   Keep port and C# in step.
2. Write/adjust xUnit tests in Core.
3. `python3 -I tools/validate.py` — advisory, must pass all 17 checks.
4. Bump `build` in `version.json`; add a `VersionEntry` to `HelpViewModel.cs` (newest
   first, **real date** — check the actual date, don't guess); update `HANDOFF.md`.
5. Package a zip ONE folder above the repo (never inside it — `*.zip` is gitignored).
   **Before packaging, diff the feature against the LAST SHIPPED zip, not just the
   working tree** (`python3 -c` unzip + grep). A feature can be fully built on disk yet
   never have been packaged — b58/b59 shipped twice without the answer-explanation code
   that was sitting in the tree the whole time. "It's done" in the working copy ≠ "the
   user has it."
6. Give git commands as one line: `git add -A; git commit -m "..."; git push`.

**CI is the real gate** — there's no .NET SDK in the authoring environment, so builds
can't be run here; validate.py + review + the ports are the local safety net. CI jobs:
`core-tests` (Ubuntu), `app-build` (Windows), `android-build` (Windows), `ios-build`
(macOS, non-blocking — hosted-runner Xcode/workload drift is not our bug).

## Hard-won rules (these have each broken a build or shipped a bug)
- **`QuizBuilder.App`: fully-qualify `System.IO.*`** (e.g. `System.IO.Path`). The WPF
  markup-compile temp project drops the implicit `using System.IO`. The compiler is the
  only thing that catches a missing namespace — validate.py can't.
- **Name a type, import its namespace.** `ImportResult` is in `.Interfaces`, not
  `.Services`; models (`QuizDocument`, `Section`) are in `.Models`. Using a type via an
  interface return doesn't import it; naming it does.
- **File formats never use `required`; plain get/set with defaults.** A new `required`
  property makes every older JSON file fail to load wholesale. New fields must be
  optional so old files still load. (`history.json` etc. serialize via
  `SettingsService.JsonOptions` — **camelCase, case-sensitive**.)
- **Store unambiguous values in files**: seconds not `TimeSpan`, ISO date strings not
  serialized `DateOnly`, a day index's meaning spelled out.
- **A user-managed list persists as DELTAS on defaults, not a frozen snapshot.** `EditorSettings`
  stores `Custom*`/`Removed*`/`Disabled*` and computes the effective set against `EditorDefaults`
  at read time. If you store the resolved list instead, new built-in defaults never reach anyone
  who ever touched the setting, and the file freezes to the defaults that existed that day.
- **One source of truth per mapping.** When a type→label and a type→body switch can
  disagree, they will (the "second switch" bug). Share one projector.
- **Crash-safe writes go through `AtomicFile`** (`Core/Services/AtomicFile.cs`) — never
  hand-roll `Delete(target)` + `Move(temp, target)`: a crash between them destroys the
  very file the temp was protecting. `AtomicFile` renames the old aside and deletes it
  LAST, so the target is never absent.
- **`{StaticResource X}` in a view must resolve to an `x:Key` in that same file or a
  dictionary it merges.** `Hint`/`Heading`/`Card` are PER-VIEW local styles, not global —
  each tab defines its own. `StaticResource` resolves at parse time and THROWS on a missing
  key, so a view constructed at startup (the shell builds every tab) takes the whole app down
  with no window and nothing logged. Compiles clean; no Core test builds a WPF view; CI
  publishes but never RUNS the exe — only validate.py check [13] or a live launch catches it.
- **Editor text fields a user types then navigates away from must commit per keystroke**
  (`UpdateSourceTrigger=PropertyChanged`), NOT `LostFocus`. The question-editor template is
  rebuilt when the selected question changes, which can happen before LostFocus fires — so the
  last edit is silently lost. Bit Hint, then Explanation. Enforced by validate.py check [14]
  for the shared Hint/Explanation bindings. (Numeric/essay fields that parse-on-commit may keep
  LostFocus deliberately — they're not in the common template and not checked.)
- **A persisted feature must reach the surface that reads the saved copy, not just the live one.**
  Explanations showed live on desktop but weren't in `AttemptQuestionRecord`, so the Player (which
  only has the record) and reopened attempts couldn't show them. Capturing into the record in
  `AttemptRecordBuilder` is what unlocked Player + web export. When adding author content, ask: does
  every take/review surface that reads from storage (not the live doc) get it?
- **MVVM Toolkit `[NotifyPropertyChangedFor(nameof(X))]` must target a DIFFERENT property**, never
  the one its own field generates (MVVMTK0015). It only fails in CI (source generator, no local MAUI
  build). validate.py check [17] guards it.
- **MAUI (Player) XAML must declare `xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"`**,
  not WPF's 2006 — the 2006 namespace breaks `x:DataType`/`x:String` and fails the MAUI XAML compile
  (invisible locally; only CI's android/ios jobs catch it). validate.py check [16] guards it. In MAUI
  templates, prefer a VM-supplied bound `Color` over a DataTrigger + in-template AppThemeBinding.
- **This project's `RelayCommand.RaiseCanExecuteChanged()` is STATIC.** Call it as
  `RelayCommand.RaiseCanExecuteChanged()`, never `someCommand.RaiseCanExecuteChanged()` — the
  instance form is CS0176 and only fails in CI (no local SDK). validate.py check [15] guards it.
- **In the PowerShell build scripts, a native tool that writes to stderr ON SUCCESS will
  throw under `$ErrorActionPreference='Stop'`.** `java -version`, and many CLIs, print to stderr
  normally; under `Stop`, `& tool 2>&1` raises a terminating NativeCommandError. Probing the JDK
  this way made the script report "no compatible JDK" with three valid ones installed. Wrap such a
  probe in `$ErrorActionPreference='Continue'` (restore it after), and prefer a non-launching
  fallback (read the JDK `release` file / folder name) so detection never hinges on the launch.
- **Never size-check an untrusted zip entry by `entry.Length`** — it's the archive's
  self-declared size and can lie (zip bomb). Bound the bytes actually read with
  `AtomicFile.CopyBoundedAsync` (or the equivalent). Applies to `.qbx` and `.xlsx`.
- **Core internals are visible to Tests only**, not App (`InternalsVisibleTo`). If App
  needs internal logic (e.g. `JsonOptions`), expose it through a Core method, don't
  reach in.
- **Persistence services**: ctor takes an `overrideDirectory` defaulting to
  `AppContext.BaseDirectory`; load-once/keep-in-memory/rewrite-on-change; tolerate a
  corrupt file by starting fresh (never throw). Personal state lives beside the app,
  never in the `.qbx`.
- **Local vs UTC**: SM-2 scheduling uses a UTC day index (leave it). Anything the user
  reads as "their day" (streaks, calendar) buckets to the LOCAL date.
- **Widen an importer → fix existing tests.** Accepting a new input changes the error
  for ALL other inputs; grep tests for the old rejection wording.

## Output format conventions
- xlsx/csv import+export share `QuizSheetSchema` (one column per repeated field, so no
  in-cell delimiter can collide). CSV quoting is RFC-4180 (`CsvGrid`).
- A deliverable asked for as a feature (not a file format) ships as the matching
  artifact; a zip is a full project snapshot — extract it over the working copy before
  git sees changes.
