# Quiz Builder — Project Handoff

**Last shipped:** v0.26.0 build 88 (stage `quizbuilder-android-parity`)
**Deliverable:** `QuizBuilder v0.26.0.88.zip` (kept in a sibling `archives/` folder, outside the repo tree)
**Status:** **b88 = add-on dictionary packs for the offline spell-checker (J's request after a real-world
NY real-estate quiz drowned the typos in domain false-positives). b87 is CI-GREEN, confirmed by J.**

---

## b88 — add-on dictionary packs (J request)

**Why:** reviewing J's 445-question NY real-estate .qbx, the offline Hunspell checker flagged ~60 domain
terms (servient, estoppel, lis pendens, escheat, habendum, seisin, …) as misspellings, burying the real
typos (onlhy, uncappped). J asked whether the checker could take add-on dictionaries (law/math/etc.).

**Design — one clean seam, no engine change.** The spell pipeline already depends on
`ISpellDictionary` (IsKnown/Suggest), implemented by `HunspellDictionary` (App, embedded en_US). b88 adds:
- Core `WordListPack` (named word set, built-in vs imported), `WordListPackParser` (parse a simple .txt:
  one word/line, `#` comments, `# name:` header; dedupe case-insensitive), and
  `CompositeSpellDictionary : ISpellDictionary` — IsKnown = base OR any enabled pack (case-insensitive),
  Suggest = base only. All pure, proven in `tools/port/dictionary_pack_port.py`, tested in
  `DictionaryPackTests`.
- App `DictionaryPackStore`: discovers BUILT-IN packs by enumerating embedded resources under
  `Resources/Dictionaries/Packs/*.txt` (drop a .txt → new pack, no code), plus IMPORTED packs copied into
  a `Dictionaries/` folder beside settings.json. Enabled ids persist in `AppSettings.Extra`
  ("spellcheck.enabledPacks"), mirroring `SpellIgnoreListStore`. Off by default.
- `OfflineSpellProvider` now composes `new CompositeSpellDictionary(base, store.EnabledPacks())` PER
  REVIEW, so toggling a pack takes effect with no restart.
- DI registers `DictionaryPackStore`. Settings UI: a "Dictionary packs" card — checkbox per pack with a
  "Built-in · N words" detail, Remove on imported packs, and "Import dictionary…" (OpenFileDialog in the
  view, mirroring the AI-key flow → `SettingsViewModel.ImportDictionaryFile`). New `DictionaryPackRow` VM.

**Bundled packs** (J chose all four): legal-real-estate.txt (164), math-measurements.txt,
medical-science.txt, us-place-names.txt (incl. Rhinebeck, Binghamton). Format = simple .txt (J's choice),
same as import.

**csproj:** `<EmbeddedResource Include="Resources\Dictionaries\Packs\*.txt" />`. New validate check **[27]**.
Core tests pass; the embedded-resource enumeration + single-file publish is the one bit only a real run
confirms (same caveat as HunspellDictionary itself). CANNOT compile/validate fully in the cloud container
(no .NET SDK, repo reached via the device FILE bridge — no shell on J's PC) — CI is the proof.

**Container note:** this build was done after a container reset; the repo was read/edited through the
remote-devices file bridge against J's folder `…\Builds\QuizBuilder`, then written back. Build/CI/publish
run on J's machine.

---

## b87 — GrammarBot + custom grammar providers (J request)

J has a GrammarBot API key and asked whether it fits the existing provider slots. It does NOT: GrammarBot
speaks its own protocol (form-encoded POST per text, LanguageTool-style `matches[]` out), not the
OpenAI chat shape the Local/Claude providers use. J chose "Both" → a dedicated GrammarBot adapter AND a
generic custom OpenAI-style endpoint.

**Enum:** `AiProvider` gains `GrammarBot` and `Custom`; `AiReviewSettings` gains `CustomEndpointUrl`
(separate from `LocalEndpointUrl` so the two don't clobber each other). Both nullable/defaulted — old
settings files load unchanged.

**GrammarBot provider** (`GrammarBotReviewProvider`, App): does NOT use `GrammarReviewEngine`'s
prompt/parse. Calls `https://api.grammarbot.io/v2/check` once per field (form: api_key, language=en-US,
text), parses `matches[]`, maps via pure Core `GrammarBotMapper.Map(fieldId, text, matches)` →
`GrammarSuggestion`. Drops matches with no replacement or an out-of-range span. Caps at 120 fields/check
(one HTTP call each). Key = the saved AI-review key. Mapping proven in
`tools/port/grammarbot_map_port.py`, tested in `GrammarBotMapperTests`.

**Custom provider**: reuses `LocalEndpointReviewProvider` (same OpenAI-chat transport) via new OPTIONAL
ctor params `apiKey` (sent as `Authorization: Bearer`) + `displayName` ("Custom"); existing local
registration unchanged (params defaulted). Reads `CustomEndpointUrl` + saved key.

**Dispatcher** routes all four (local/claude/grammarbot/custom); **DI** (App.xaml.cs) constructs the two
new ones. **Settings UI**: dropdown gains both; cloud notice is now a VM property `CloudNoticeText`
(names the actual destination — Anthropic / grammarbot.io / your URL); new Custom-URL field
(`AiCustomEndpointUrl`); model field shows for all OpenAI-style providers (`UsesModel`); removed the stale
"running the check is coming later" hint. Single shared key box serves whichever provider is selected
(switching providers re-enters the key — acceptable, matches prior single-key model).

New validate check **[26]**. ALL 26 PASS. Dispatcher ctor changed — only the DI call constructs it (no
mocks). CANNOT verify the live GrammarBot/custom HTTP here — shapes follow GrammarBot's documented
/v2/check API; J's real key is the confirmation. CI proves compile.

---

---

## Spell-check confirmation (J asked): Replace DOES work

`SpellCheckViewModel.Replace` → `SpellFixApplier.Apply` splices the correction at the exact offset,
routes through `IQuizDocumentService` (title/description/section/study-card use dedicated calls;
question-internal raw-sets + `NotifyQuestionChanged`), captures undo, handles a word appearing twice in
one field (only the targeted instance), and re-runs the review. Confirmed working, no change needed.

## b86 — question/card numbers in the review dialogs (J request)

**Finding:** the spell + grammar dialogs grouped by section and labelled the field ("Choice", "Question
prompt") but didn't say WHICH question. J wanted the question number, and the same for flash cards.

**Fix:** `TextField` gained `int? ItemNumber` — the 1-based position of the owning item (question within
its SECTION, resetting each section; study card within the deck). Computed in
`DocumentTextInventory.Enumerate` (question loop counter → threaded through `AddTypeSpecific`/`AddChoices`/
`AddStringList`/inline match+rubric; study-card loop counter). Quiz title/description and section titles
carry null. New `TextField.WhereLabel` renders "Q{n} · {label}", "Card {n} · {label}", or just {label}.
Both dialogs switched to it: `SpellCheckViewModel.Where => Field.WhereLabel`, and the grammar row passes
`field.WhereLabel`.

Proven in `tools/port/review_item_number_port.py` (per-section reset + label format). C# tests: numbering
resets per section, choices inherit their question's number, cards numbered in deck, quiz/section fields
null, WhereLabel format. New validate check **[25]**. ALL 25 PASS.

`TextField` ctor param is optional (additive — existing test constructions unaffected); Enumerate
signature unchanged (private helpers only). Core + App VMs, ordinary risk.

**Next (b87):** GrammarBot provider + generic custom provider. J has a GrammarBot API key; GrammarBot uses
its OWN API (form-in, matches[]-out), NOT the OpenAI-style chat shape the current LocalEndpoint/Claude
providers speak — so it needs a dedicated adapter, not a drop-in enum value. J chose "Both": a dedicated
GrammarBot option AND a generic custom (OpenAI-style) endpoint+key option. Provider enum is
`AiProvider { Off, LocalEndpoint, Claude }` in ISettingsService.cs:528; keys via DPAPI TokenProtector.

---

---

## b85 — bank image extension from content, not filename (review #5)

`QuestionBankService.SetImage` named the sidecar file `{hash32}{ext}` where `ext` came from the upload's
FILENAME. So the same bytes added as `photo.png` and `photo.jpg` hashed identically but got two paths →
two identical files. Fix: new private `SniffImageExtension(byte[])` reads the magic bytes (PNG/JPEG/GIF/
BMP/WEBP, with the RIFF-but-not-WEBP trap handled) and that wins; `SafeExtension(filename)` is the
fallback only when bytes match nothing. Now identical content → identical path → one file.

Proven in `tools/port/image_sniff_port.py`. The sniffer is private (tested via `SetImage` behaviour, the
right level): `FakePng` helper upgraded to a real 8-byte PNG signature so existing image tests exercise
the sniff path; added `SameImageUnderDifferentUploadNamesDedupesToOneFile` (.png + .jpg names, same bytes
→ one `.png` file) and `UnrecognisedBytesFallBackToTheFilenameExtension`. validate.py: ALL 24 PASS.

Core-only, no signature changes (private method added). Ordinary risk.

**Review status: COMPLETE.** #1 atomic writes ✓(b82) · #3 answer lock ✓(b83) · #6/#7/#8 perf ✓(b84) ·
#5 image dedup ✓(b85). #2 folded into #1. Preview virtualization deliberately deferred (see b84 notes;
revisit only on a real preview slowdown). Nothing else actionable remains from the 2026-12-09 review. Open
feature backlog: audio/video in questions (deferred by J, multi-build effort — scope it when asked).

---

---

## b84 — large-quiz performance (review #7 + #6 + #8)

**#7 virtualize the take window.** `TakeQuizWindow`'s question host was a plain `ItemsControl` inside a
`ScrollViewer` — no virtualization, so a 400+ Q sitting realized every question's visual tree at once
(slow open, heavy memory). Changed to a `ListBox` that OWNS its scroll (`CanContentScroll=True`,
`VirtualizingStackPanel.IsVirtualizing`, `Recycling`), with an `ItemContainerStyle` stripping all
selection/hover/focus chrome so it still reads as a plain list. Removed the outer `ScrollViewer` (an outer
scroller gives infinite height → defeats virtualization); the host is now in a `DockPanel` with the quiz
description **pinned** at top (`DockPanel.Dock=Top`) — J chose "pin it" over "scroll with questions".
Resume-scroll (b76) rewritten: `ListBox.ScrollIntoView(item)` instead of
`ItemContainerGenerator`-by-index (which returns null for virtualized off-screen rows). New validate
check **[24]** locks this in (ListBox + settings + ScrollIntoView, no index-container lookup).

**#6 bank thumbnail cache.** `BankEntryRowViewModel.ImageBytes` read the sidecar file on every binding
evaluation; now reads once and caches (`_imageLoaded`). Rows are rebuilt when their entry changes, so no
staleness.

**#8 cached All() sort.** `QuestionBankService.All()` re-sorted the whole list each call (several per
refresh). Now caches the newest-first snapshot in `_sortedCache`, invalidated in `Persist()` (every
mutation routes through it) and `Load()`. Test added: All() still reflects adds/removes/edits.

**DELIBERATELY NOT DONE — preview virtualization.** The review listed take AND preview. Preview
(`PreviewView`) is a TWO-LEVEL grouped list (Sections → Questions) inside a fixed-width "paper" Border,
with title/description/pass-mark/section-headers structurally interleaved. WPF doesn't virtualize nested
ItemsControls under an outer scroller; doing it right means flattening sections+questions into one list
with group headers — a bigger rewrite that changes the paper look, for a surface that's a quick glance
(not sat through like the take window). Judged high-risk / low-reward; left as-is. Revisit only if J hits
a real preview slowdown on the 400+ quiz.

WPF/Core only — ordinary risk, but #7 is a structural layout change so eyeball the take window after CI.
ALL 24 PASS.

**Review status:** #1 ✓(b82) · #3 ✓(b83) · #6/#7/#8 ✓(b84). Remaining: #5 (sidecar image extension from
bytes) — small, can ride any bank build. #2 folded into #1. Preview virtualization intentionally deferred
(above). That's the end of the review's actionable list except #5.

---

---

## b83 — study-mode answer lock after Check (review fix #3)

**Finding:** in immediate-feedback mode, after "Check answer" showed Correct/Not-quite, nothing stopped
the taker changing the answer. The verdict + explanation on screen then described the OLD answer while
the stored answer (and the final grade, which re-reads it) was different. The review called this out for
the player; on audit the DESKTOP had the identical gap (`TakeQuestionViewModel`), so both were fixed.

**Fix — a `CanEdit` gate (= not-yet-checked) on both take VMs:**
- Player (`QuestionPresenters.cs`): base `QuestionPresenter.CanEdit => !IsChecked`, notified off
  `IsChecked`. Every one of the nine input mutations hard-guards `if (!CanEdit) return;` — the
  presenter methods (Select/Toggle/ChooseTrue/ChooseFalse/Move) and the `OnXChanged` of the text/picker
  presenters (short answer, numeric, essay, dropdown). The two child VMs that held only the answer
  (`BlankField`, `MatchRow`) got a `Func<bool> canEdit` ctor param (= `() => CanEdit`) and guard in their
  OnChanged. TakePage.xaml binds the answer host's `IsEnabled` to `CanEdit` (visible half).
- Desktop (`TakeQuizViewModel.cs`): `TakeQuestionViewModel.CanEdit => !_checked`, notified off IsChecked.
  Guarded setters: TextAnswer, BoolAnswer, `TakeChoiceViewModel.IsSelected`, blank `Text`, match
  `Selected`, and `MoveSequenceItem`. TakeQuizWindow.xaml wraps the per-type answer `ContentControl` with
  `IsEnabled={Binding CanEdit}`; Check/verdict/explanation stay interactive.

**Not unit-testable here** (both are App/MAUI VMs; Tests references Core only) — guards are simple
early-returns, proof is CI compile + inspection, and `QuizGrader.GradeOne` (the grader they use) is
already Core-tested. New validate check **[23]** asserts both apps expose `CanEdit`, guard a mutation on
it, and bind IsEnabled to it — so a refactor can't silently drop the lock. ALL 23 PASS.

**Review status:** #1 atomic writes (b82) ✓ · #3 answer lock (b83) ✓. Next cluster: #7 virtualize desktop
take/preview (MUST ship with a resume-scroll change — ContainerFromIndex returns null under
virtualization) + #6 thumbnail cache + #8 cached All() sort. #5 (sidecar extension from bytes) can ride a
bank build. #2 (token) was folded into #1.

---

---

## b82 — crash-safe writes for all data stores (review blocker #1)

**The review finding:** a torn write (crash / pulled drive / full disk mid-save) could truncate a JSON
store, which Load then reads as empty → silent total data loss (bank, history, paused quizzes, review
progress, streaks, player library).

**Correction to the review writeup:** `AtomicFile` (temp-write + atomic swap + `.bak` recovery) already
existed from b55 and was ALREADY used by `SettingsService` and `StudyActivityStore` — so 2 of the stores
were safe; the finding was really "the other stores were never migrated to the existing helper", not
"no atomic writes anywhere". Severity unchanged for the un-migrated ones.

**Migrated to `AtomicFile.Write` + `RecoverIfInterrupted` on load:**
- Core: `QuestionBankService`, `AttemptHistoryService`, `PausedAttemptService`, `ReviewProgressStore`.
- Player: `QuizLibraryService` (the library index — player-only, uses `QuizBuilder.Core.Services.AtomicFile`).
The Android player **is covered**: it consumes the same Core stores via `FileSystem.AppDataDirectory`
(MauiProgram DI), so the Core migration fixes the player's history/paused/review/streaks for free; the
library-index fix is the only player-specific change.

**No new logic** — AtomicFile's behaviour was already proven in b55's port; this is adoption. New tests
in QuestionBankServiceTests: recovery-from-.bak and live-file-always-complete. New validate check **[22]**
fails the build if any of the 7 stores writes its own path with a bare `File.WriteAllText`. ALL 22 PASS.

**Still open from the review (not yet built), in J's recommended order:** #3 lock answer after Check in
study mode (player correctness); then the large-quiz perf cluster (#7 virtualize the desktop take/preview
— MUST ship with a resume-scroll change since ContainerFromIndex returns null under virtualization — plus
#6 thumbnail cache, #8 cached All() sort); #5 derive sidecar image extension from bytes can ride any bank
build. Full review doc: see the review delivered in chat on 2026-12-09.

---

---

## b81 — guided tour caught up for b78–b80 (copy-only, desktop only)

Audited both tours after the batch. **Android player tour: no change needed** — images-in-bank, bank
tags/difficulty and answer-key export are all desktop *authoring* features that never surface in the
player, and the player tour already covers immediate feedback + smart resume (b77). **Desktop tour:**
folded two mentions into existing steps (no new steps):
- "Build your quiz" — now notes a question can carry an image and "Save to bank".
- "Reuse and share" — bank is now "tag them and set a difficulty… each can carry its own image", and
  Publish now lists "or a printable answer key (correct answers and explanations)".

No SeenKey bump on desktop (its onboarding re-show mechanism differs from the player's; a changelog entry
covers returning users). validate.py: ALL 21 PASS. Copy-only, no logic.

---

---

## b80 — standalone answer-key export (last of J's batch)

**What J chose:** an author key (questions + correct answers + explanations) added to the existing
Publish export flow — not a graded-attempt report.

**Approach — a render mode, not a new exporter.** The HtmlExporter already had `ShowAnswers` (marks
correct answers *inside* the full quiz) and a complete `AnswerText(compiled)` covering every question
type. b80 adds `HtmlExportOptions.AnswerKeyOnly` (+ `IncludeExplanationsInKey`, default true): in that
mode `AppendQuestion` emits number + prompt + correct answer + explanation and RETURNS — no interactive
body (no option lists/blanks/answer lines), no hint (that's for a taker, not a marker). Header gains an
"Answer key — correct answers and explanations" label; new `.explanation` CSS (primary-accent left
border). Because it's the same exporter, the key's numbering/sections/wording always match the quiz.

**Publish wiring:** `PublishViewModel.ExportAnswerKeyAsync(path)` renders with `AnswerKeyOnly = true` and
sets `ImageDataUriResolver = _package.GetImageDataUri` (question images are worth keeping on a key, and
the file stays self-contained). New "Answer key" card in PublishView.xaml + `OnExportAnswerKeyClick`
(SaveFileDialog, suggests "<quiz> answer key.html"). Self-contained HTML → browser "Save as PDF", same
PDF route as the rest of Publish.

**Note:** the pre-existing "Include the answer key" checkbox on the Web-page card is unchanged — it still
marks answers inside the FULL quiz export. The new card is the compact standalone key. Two different
artifacts, intentionally both kept.

Tests: 4 new HtmlExporter answer-key tests (shows answer+explanation; omits distractors; omits absent
explanation; can suppress explanations). HtmlExportOptions change is additive — all `.Render(` callers
use object initialisers, nothing breaks (swept App+Core). validate.py: ALL 21 PASS (new check **[21]**).

WPF/Core only — ordinary risk, CI is the proof.

---

---

## b79 — question-bank entry images (J request 1 of the 4-item batch)

**Store (J chose sidecar over base64):** a `question-bank-images/` folder beside `question-bank.json`,
content-addressed by SHA-256 → first 32 hex chars + extension, under the prefix — EXACTLY the quiz
package's `images/` scheme, so the two are visibly parallel. `BankEntry.ImageRelativePath` (new nullable
field, null default so old files load) points into it.

**Service (`IQuestionBankService`):** `SetImage(id, bytes, originalFileName)` (writes sidecar, repoints
entry, GC's the old file if now unreferenced), `ClearImage(id)`, `GetImage(relativePath)`. `Remove` and
replace/clear all call `CollectOrphanImages()`, which deletes sidecar files no entry references, using
pure `BankImageGc.Orphans` (proven in `tools/port/bank_image_gc_port.py`, tested). `FullImagePath`
strips directory parts (path-traversal guard); `SafeExtension` mirrors the package's.

**The bridge (the important bit):** a bank entry has no package, so on pull `QuestionBankViewModel.
AddEntryToQuiz` reads the sidecar bytes and calls `IQuizPackageService.AddImage(bytes, path)`, repointing
the cloned question's `ImageRelativePath` at the PACKAGE path. Injected `IQuizPackageService` (singleton,
same instance the editor uses). If the sidecar bytes are gone, the question arrives image-free rather
than failing the pull.

**UI:** each bank row gained an image strip under it — thumbnail (via existing `BytesToImageConverter`),
`Add image`/`Replace image` (opens OpenFileDialog in `QuestionBankView.xaml.cs` via the VM's
`ImageAttachRequested` event, mirroring the editor's attach), and `Remove image`. `ImageBytes` loads
lazily per row so a long bank doesn't read every file up front.

**Interface changed again** — swept all 3 projects for implementors (only `QuestionBankService`) and row
constructions (only the one in the VM). No mocks. validate.py: ALL 20 PASS (new check **[20]**).

WPF-only (desktop) — ordinary risk, CI is the proof.

---

---

## b78 — question-bank tags + difficulty (J request 2 of a 4-item batch)

**Replaces** `BankEntry.Category` (one free-text string) with `List<string> Tags` + `BankDifficulty`
enum (Unspecified/Easy/Medium/Hard). `Category` stays on the model ONLY so old question-bank.json files
deserialize; on load the service migrates a non-empty Category into Tags (when Tags empty) then clears
it, so new saves carry Tags alone. Idempotent & convergent.

**Shared pure logic:** `QuizBuilder.Core/Services/BankTagging.cs` — `NormaliseTags` (trim/blank/dedupe
ci, order-preserving), `Migrate`, `MatchesFilter` (tag AND difficulty; null/Unspecified = any),
`DistinctTags`. Proven in `tools/port/bank_tags_port.py`, tested in `BankTaggingTests` +
`QuestionBankServiceTests` (incl. a raw-JSON legacy-migration test). New validate check **[19]**.

**Service API changed** (`IQuestionBankService`): `Add(q, tags?, difficulty?)`, `SetTags`,
`SetDifficulty`, `Tags()` replace `Add(q, category)`, `SetCategory`, `Categories()`. Callers updated:
`QuizBuilderViewModel.SaveToBank` (no args now) and `QuestionBankViewModel` (tag+difficulty filters,
comma-separated tag editing, difficulty combo). New `BankDifficultyLabelConverter` renders Unspecified
as "Any difficulty".

**UI:** bank tab filter bar = Tag combo + Difficulty combo (+ existing Add-to-section). Each row = tags
textbox (comma-separated) + difficulty combo + Add to quiz + Delete.

validate.py: ALL 19 PASS. (WPF-only; can't compile here — CI is the proof, but this is desktop WPF not
MAUI so the risk is ordinary.)

**CI fix (same build):** first b78 push failed core-tests — `MobileReadPathContractTests.cs:123` still
called the old `bank.Add(q, "General")`. I'd updated QuestionBankServiceTests and QuizBuilderViewModel
but missed this third caller (compiler stops at the first error, so a single grep-miss = a red CI).
Fixed to `Add(q, new[] { "General" })`. **[LESSON] When changing a Core service signature, grep ALL
THREE projects (App, Tests, Player) for callers before packaging — not just the obvious one. Tests
count as callers.** Considered a validate.py guard but a regex for "bare string as 2nd Add arg" gives
false positives on `new[] { "a" }`; the discipline (grep callers) is the fix, not a brittle check.

---

---

## b77 — guided tour brought current (copy-only)

**Why:** audited both tours against the full changelog. They were last refreshed in b61 and did NOT mention
three features shipped since: immediate feedback (b70/b75), resume-at-first-unanswered (b76), and the
"allow going back" toggle (b76). Everything else (explanations, hints, Ω special chars, analytics,
practise-wrong, study cards/flash cards, review + streaks, question bank, publish, GitHub, CSV import)
was already covered and left as-is.

**Changes — no new steps, folded into existing ones to keep the step counts (desktop 7, Android 5):**
- Desktop `OnboardingContent.cs`: "Set it up and style it" step now mentions Immediate feedback and the
  back-nav toggle; "Check it, then take it" step now mentions pause/resume landing at the first unanswered
  question.
- Player `GuidedTourViewModel.cs` / `PlayerTourContent`: "Take it" step now mentions immediate feedback
  and the smarter resume. **SeenKey bumped v1 → v2** so existing users see the tour once more (this is the
  intended mechanism — the comment on SeenKey documents it).

Copy-only; no logic, so nothing to port. validate.py: ALL 18 PASS.

**Outstanding backlog as of b77 (nothing in-flight; J to prioritise):**
- **[CORRECTION b78] Spell/grammar tier-3 is DONE, not pending.** An earlier handoff note (predating the
  work, pre-compaction) listed the review UI + AI pass as "not built". On audit at b78 the code is all
  present and wired: `LocalEndpointReviewProvider`, `ClaudeReviewProvider`, `DispatchingGrammarProvider`
  (DI in App.xaml.cs), `GrammarCheckWindow` + `GrammarCheckViewModel` (scope = section/study-cards/whole
  quiz, accept/reject diff rows, undo via SpellFixApplier, cancellable), an "AI grammar check" button on
  the QuizBuilder tab, and Settings provider dropdown (Off / Local endpoint / Claude) with cloud-data
  notice and API-key handling. The offline spell-check + manual-correction entry (b65) is also shipped.
  Nothing left to build here. **[LESSON reinforced] trust the code over the handoff prose — the notes
  lag, especially across compactions.**
- **Nice-to-haves:** ~~multiple tags / difficulty on bank entries~~ (DONE b78); question-bank images
  (b79, in progress); printable graded answer key (b80, planned); audio/video in questions (big lift,
  deferred by J to later).
- **Explicitly declined / off-roadmap:** per-question timing (not a speedrun); dark mode (already exists —
  "Dark Exam" theme); per-question "lock this one" nav control; desktop sequential one-at-a-time take.
- **iOS:** builds as a canary in CI but not shipped — J's call.

---

## b76 — resume position + back-navigation toggle (J request)

**J's two asks:** (1) resuming a paused sitting should land on the last-answered/first-unanswered
question, not question 1 — he built a 400+ question quiz and had to trudge through all the answered
ones; (2) a toggle, on both apps, for whether the taker can go back to a previously answered question.

**Shared logic (the anti-drift move):** `QuizBuilder.Core/Services/SittingNavigation.cs` —
`ResumeIndex(IReadOnlyList<bool> answered)` = first `false`, else last index, else 0; and
`BackNavigationEnabled(allowBack, instantFeedback)` = `allowBack && !instantFeedback`. Proven in
`tools/port/resume_nav_port.py`, unit-tested in `SittingNavigationTests.cs`, and **both** take surfaces
must call it (new validate check **[18]**). This is deliberately one definition because resume/nav is
exactly the kind of cross-surface logic that has drifted here before.

**Resume position:**
- Player (`TakeViewModel.Load`): `Index = ResumeIndex(...)` over `!presenter.Answer.IsEmpty`, then
  `ShowCurrent()`. Fresh sitting → all empty → 0 (unchanged behaviour). Resumed → first gap.
- Desktop take is a single scrollable list (no pager), so "resume position" = scroll-to. `TakeQuizViewModel`
  computes `ResumeFirstUnansweredIndex` (null on fresh / fully-answered). `TakeQuizWindow` scrolls that
  container into view on `Loaded` via a `DispatcherPriority.Background` deferral (containers must be
  generated first) + `BringIntoView()`. Named the ItemsControl `QuestionsHost`.

**Back-navigation toggle:**
- Author setting: `QuizSettings.AllowBackNavigation` (default **true**, nullable-safe so old files load
  with free nav). UI in `SettingsView.xaml` under "After completion", `IsEnabled` bound to
  `AllowBackNavigationEnabled` (= `!InstantFeedback`). Its hint spells out that desktop's all-at-once
  page is always navigable; the toggle governs the one-at-a-time player.
- Player per-device mirror: `PlayerPreferences.AllowBackNavigation` (default true) +
  `BackNavigationEnabled` (routes through Core helper). `TakeViewModel` snapshots `_allowBack` at Load;
  `CanGoPrevious = _allowBack && !IsFirst`; the Back button's `IsVisible` binds `AllowBack` so a
  forward-only sitting simply has no Back button (not a greyed one). Home switch in `HomePage.xaml` with
  `IsEnabled={BackNavEnabledSetting}` so it greys while immediate feedback is on.

**The interaction decision (enforced, not left to the user):** immediate feedback forces back-nav OFF
regardless of the toggle — once a question shows Correct/Not-quite, letting the taker flip it corrupts
the score. Both surfaces enforce via the Core helper; both UIs grey the toggle while feedback is on.
Resume position is independent of all this — resume always lands where work left off.

**Not built (judged out of scope):** per-question "lock this one" control (more surface than it earns);
desktop sequential one-at-a-time mode (desktop stays all-at-once by design).

**CANNOT compile MAUI locally — CI is the proof.** Player changes (TakeViewModel, HomeViewModel,
PlayerPreferences, TakePage/HomePage XAML) are by inspection + validate guards. validate.py: ALL 18 PASS.

---

**Identity persistence (J-reported bug):** identity lived only in `QuizSessionService` memory, so Android
recycling the process dumped the taker back to the name/email screen. Now persisted in MAUI Preferences
(`taker.firstName/lastName/email`): `QuizSessionService` loads it in the ctor (`LoadSavedIdentity`),
`SetIdentity` saves it, `ClearIdentity` removes it, `HasIdentity` reports completeness. `IdentityPage`
auto-skips to `library` on FIRST appearance when `HasIdentity` (one-shot `_autoSkipChecked` guard so a
deliberate back-nav doesn't bounce forward). Relative route "library" (not //library -- it's a
RegisterRoute, not a shell item).

**Immediate feedback on Android (last parity gap from b70 desktop):** the Player take flow is already
one-question-at-a-time (ideal), and the Player runs no timed exams, so no timed-quiz exclusion needed.
Added to `QuestionPresenter` base: `InstantGrader` (set per-presenter), `[RelayCommand] Check` ->
`QuizGrader.GradeOne` (same rules as final grade), `IsChecked`/`ShowVerdict`/`VerdictText`/
`ShowExplanation`. `QuizSessionService.Grader` exposes the grader. New `PlayerPreferences.InstantFeedback`
(per-device, default off). `TakeViewModel.Load` sets each presenter's grader when the pref is on.
`HomeViewModel.InstantFeedback` + a Switch on HomePage. TakePage shows Check button + verdict + a
SurfaceVariant explanation card.

**All three MAUI compile-error guards held** (checks [15]-[17]); new MAUI code self-checked clean.
validate.py: ALL 17 PASS.
**[NOTE] Android parity now covers: analytics, practice-wrong, streaks, immediate feedback, and
persisted identity. Still no local MAUI build -- CI is the proof.**

**The error (from CI log):** `AnalyticsViewModel.cs(59): MVVMTK0015 -- [NotifyPropertyChangedFor]
target "HasStatistics" has no (other) matches`. The Player's AnalyticsViewModel (built a prior session)
put `[NotifyPropertyChangedFor(nameof(HasStatistics))]` on the field `_hasStatistics` -- i.e. the
generated property notifying ITSELF, which MVVMTK0015 forbids. (`HasSections`/`HasWrong` attributes were
fine -- those point at real computed properties.) Fix: removed the self-referential attribute. **New
validate.py check [17]** flags a NotifyPropertyChangedFor that targets the property its own field
generates (verified fails-on-bad / passes-on-fix). validate.py now has 17 checks.
**[LESSON] the b73 namespace fix was necessary but not sufficient -- fixing one MAUI compile error can
reveal the next, since the compiler stops at the first. The streak namespace bug masked this pre-existing
MVVMTK0015 in a neighbouring file. Each CI round surfaced one more; now three MAUI-only error classes are
encoded as checks [16] (x: namespace) and [17] (self-notify), plus [15] (static command) for desktop.**
**[NOTE] still no local MAUI build -- b74 Player fix is by the CI error text + inspection; CI is the proof.**

**The Android/iOS break:** `StreaksPage.xaml` (b71) declared the WPF `x:` namespace
`winfx/2006/xaml` instead of MAUI's `winfx/2009/xaml`, breaking `x:DataType`/`x:String` in the MAUI
XAML compile -- app-build (desktop) passed in b72 but android-build + ios-build failed. Fixes:
(1) 2009 namespace; (2) removed the `x:String`-typed weekday BindableLayout -> a fixed 7-col Grid of
plain labels; (3) removed the day-cell DataTrigger + in-template AppThemeBinding -> `StreakDay` now
carries `CellColor`/`TextColor` (MAUI `Color`) computed in the VM from `Application.Current.RequestedTheme`,
bound directly; StrokeShape shorthand. **New validate.py check [16]** flags any Player .xaml declaring
winfx/2006/xaml (verified fails-on-bad / passes-on-fix). validate.py now has 16 checks.
**[LESSON] MAUI XAML needs the 2009 x: namespace; the WPF 2006 one compiles nothing. And keep template
visuals trigger/AppThemeBinding-free when the VM can supply a bound Color -- fewer MAUI-compiler
gotchas. Both are now encoded (check [16]) or avoided.**
**[NOTE] still can't compile MAUI locally -- b73's Player fixes are by inspection against working pages;
CI is the proof. If android-build still fails, the error text pinpoints it.**

**The break:** `TakeQuizViewModel.CheckThisAnswer` called `CheckCommand.RaiseCanExecuteChanged()` --
but `RelayCommand.RaiseCanExecuteChanged()` is STATIC (CS0176). Only `app-build`/`ios-build` caught it
(core-tests + android-build happened to pass); no .NET SDK locally so validate.py had to grow a check.
Fix: call `RelayCommand.RaiseCanExecuteChanged()` statically. **New validate.py check [15]** flags any
`<ident>Command.RaiseCanExecuteChanged(` that isn't the `RelayCommand.` static form -- verified it fails
on the bad line and passes on the fix. validate.py now has 15 checks.
**[LESSON] a static method called on an instance is CS0176 -- invisible to Linux-only tooling until CI.
When a shipped build breaks CI on a specific compiler rule, encode that rule in validate.py so the whole
class is caught pre-push, not just the one instance.**

**b70+b71 content still in this build (see entries below).** validate.py: ALL 15 PASS.

---

### Earlier status (b71): Analytics + practice-wrong-answers AND study streaks on the ANDROID player, and the clipped "Study cards" button fix.

**Study streaks (Android, this pass):** reuses Core `StudyStreakService` + `StudyActivityStore` (the
store takes an override dir -> `FileSystem.AppDataDirectory`, registered in MauiProgram). A study day is
recorded on quiz submit (`QuizSessionService`, injected `IStudyActivityStore`, best-effort try/catch) and
on each spaced-repetition grade (`ReviewViewModel`, same). New `StreaksViewModel` (CommunityToolkit;
`Summarize` + `MonthCells`, pads the month to a Sunday-first grid) + `StreaksPage.xaml` (summary tiles +
FlexLayout wrap calendar, filled cells = study days). Route "streaks", DI, Home button + `StreaksCommand`.
Both changed ctors (QuizSessionService, ReviewViewModel) are DI-resolved only -- no direct `new` sites.

**Clip fix (Android):** the flash-cards Review row ("Both / Questions / Study cards") was a
`HorizontalStackLayout` (fixed row) so the widest label overflowed and clipped. Now a `*,*,*` Grid with
`FontSize=14` + tight padding -- equal columns always fit. `StudyCardsPage.xaml`.

**[NOTE] Analytics parity was already built in a PRIOR session (b71 base) -- my context was compacted so
I re-verified before adding. Lesson lived out: check what the Player already has before "porting" it.**

**All MAUI/Player code -- CI is the only build/gate (no Android SDK locally).** Reuses shared Core
(`QuizStatisticsService`, `WrongAnswerSelector`), so no new analytics math.
- `QuizSessionService.StartPractice()` -- builds a transient one-section doc of CLONES of the taker's
  wrong questions (`WrongAnswerSelector.SelectWrongQuestions` on `ForQuizAndTaker`), keeps the quiz Id so
  history stays unified, compiles + starts a take. Mirrors desktop `CompileWrongAnswersPaper`. Plus
  `WrongAnswerCount()` for the button. (Added `using QuizBuilder.Core.Models;` -- no clash, Player.Models
  only has TakeSession/TakerIdentity.)
- `AnalyticsViewModel` (CommunityToolkit, Attach/Detach on history like HistoryViewModel) +
  `AnalyticsPage.xaml` -- Progress / Time-to-pass / Areas-to-improve / "Practise wrong answers" button.
  Route "analytics" (AppShell), DI (MauiProgram), Home button + `AnalyticsCommand` (HomeViewModel/Page).
- **[MAUI TRAP AVOIDED]** the section list uses `BindableLayout` on a VerticalStackLayout, NOT a
  CollectionView -- a CollectionView nested in the page's ScrollView collapses/double-scrolls on Android.
- Player uses its fixed default `QuizSettings` (so PassPercentage = the mark it already grades against;
  projection is consistent). Tour's "See how you did" step now mentions Analytics.

**Deferred (parity phase 3):** ~~study streaks~~ (DONE this build). Remaining: immediate-feedback study
mode on Android (desktop got it in b70); a quick light/dark toggle. Old note kept for context below.
**Was deferred (parity phase 2, now done):** study streaks / review calendar on Android (Core `StudyStreakService`/
`StudyActivityStore` exist and are reusable); and surfacing immediate-feedback (b70) on Android if wanted.

**Prior (b70):** immediate per-question feedback on desktop (`QuizGrader.GradeOne`, `InstantFeedback`
setting, Check button). Dark mode NOT built -- "Dark Exam" theme already exists.

validate.py: ALL 14 PASS (desktop; Player verified by CI compile).

**Immediate feedback:** `QuizSettings.InstantFeedback` (default false, nullable-safe). When on AND the
quiz is NOT timed, each `TakeQuestionViewModel` gets an instant grader and a `CheckCommand`:
`QuizGrader.GradeOne(compiled, answer)` (new, on `IQuizGrader`) grades ONE question with the SAME
`Score` rules as the full grade -- so an instant verdict can never disagree with the final one (pinned
by `GradeOneAgreesWithTheFullGrade...` test). Checking reveals a verdict ("Correct"/"Not quite", Accent
vs TextSecondary -- no new theme brushes) and the explanation (`ShowExplanation` now also true when
`_checked`, not only on submit). Timed quizzes pass a null grader (revealing answers mid-exam defeats
the timer). Settings UI: a checkbox under "After completion". No fakes implement IQuizGrader, so adding
the method broke nothing.

**[DECISION] dark mode NOT built -- it already exists.** BuiltInThemes has "Dark Exam" (IsDark=true),
selectable on the Theme tab; building a dark mode would duplicate it. The real a11y gap is keyboard
shortcuts in the Take flow, which needs WPF input testing this environment can't do -- offered as a
focused next build rather than shipped unverified. Only the verifiable feature went in b70.

**Prior (b69):** removed the Analytics "Time per section & question (coming soon)" card -- per-question
timing is OFF the roadmap (quiz-taking isn't a speedrun). Core `SecondsSpent`/`HasTimingData` remain
dormant/tested; no UI implies a stopwatch.
**[LESSON] don't let a metric's availability drive the product: just because per-item timing CAN be
captured doesn't mean it should be surfaced -- it would push speed over learning. The right time stat
here is pace per attempt, not per question.**

validate.py: ALL 14 PASS.

---

### Earlier status (b68): desktop Analytics tab -- progress, areas-to-improve (per-section accuracy), retake-trouble-areas, and a rough time-to-pass estimate.

**Scope (J chose "phased: stats screen first"):** this round = the screen from EXISTING data + start
capturing section tags. Deferred to next round: surfacing per-question/section TIMING views, and Android
parity. Time-to-pass estimate blends trend + weak-area gap (J chose "both combined").

**Core (`QuizStatisticsService` + `IAttemptHistoryService`):**
- `AttemptQuestionRecord` gained `SectionId`, `SectionTitle`, `SecondsSpent` (all nullable/default,
  file-format safe). Section tags captured now; `SecondsSpent` left null in the current all-at-once take
  form (see honesty note). `CompiledQuestion` gained `SourceSectionId`/`SectionTitle`, set in the
  compiler; `AttemptRecordBuilder.ToRecord` copies them.
- `QuizStatistics` gained `Sections` (per-section accuracy, worst first), `WeakSections` (below pass),
  `Projection` (`PassProjection`: AlreadyPassing / AttemptsToPass / StudyMinutes), `HasTimingData`.
  `Compute(records, passPercentage?)` overload (old signature still works). Projection math
  (least-squares slope -> attempts; weak-question count x gap -> minutes; blend) proven in
  `tools/port/analytics_port.py` and exposed as `internal ProjectToPass` for direct testing.

**Desktop UI:** new `NavDestination.Analytics` (inserted after Take; persisted by NAME so stored
LastActiveTab is safe) + nav item (ShellViewModel) + `AnalyticsView(Model)` + DI (App.xaml.cs) +
RegisterView (ShellWindow). The screen: Progress card, Time-to-pass card (hidden when no data; shows a
"not trending up yet" note on a flat trend), Areas-to-improve (section list worst-first + "Retake
trouble areas" button that navigates to Take), and a timing-coming-soon card shown until timing exists.
`EnsureFresh()` on IsVisibleChanged so it reflects an attempt just taken.

**[HONESTY NOTE] per-question timing NOT fabricated:** the current take is one scrolling list with a
single Submit -- there is no truthful per-question time (the taker scrolls freely). So `SecondsSpent` is
recorded as null, and the UI says timing "will appear once it's being recorded," rather than showing a
fake 0. Accurate timing needs a paged take mode (next round). Section tags ARE truthful and power
areas-to-improve today.

Tests: `WrongAnswersAndStatsTests` +5 (section accuracy/ordering/weak, timing null-until-recorded,
projection: already-passing / improving / flat / no-data); `AttemptHistoryServiceTests` +1 (section +
timing round-trip, null stays null). Tour updated. validate.py: ALL 14 PASS.

---

### Earlier status (b67): GitHub Release publisher script (publish-release.ps1/.bat). Dev tooling; no app change.

**`publish-release.ps1` + `publish-release.bat`:** reads version.json -> tag `v<maj.min.pat.build>`,
locates the desktop zip (`..\..\archives\QuizBuilder v<ver>.zip`, newest-fallback) and the signed APK
(`QuizBuilder.Player\bin\<cfg>\net10.0-android\*-Signed.apk`, staged to a version-named temp file),
then `gh release create <tag> <zip> <apk> --generate-notes` (or `gh release upload --clobber` when the
release exists and `-Force`). Flags: `-Build` (runs build.bat + build-android.ps1 first), `-Draft`,
`-Prerelease`, `-Force`, `-Repo owner/name`, `-AndroidConfiguration Debug|Release`, `-Target <branch|sha>`.
`.bat` passthrough: build / release / draft / prerelease / force / repo= / target=.
Preconditions checked up front: `gh` present + `gh auth status` (stderr-trap neutralised with
EAP='Continue', same discipline as the JDK/build probes). gh tags at the remote default branch's HEAD,
so the note tells the user to push the build commit first or use -Target.
**[NOTE] validate.py's batch-CRLF check caught the new .bat shipping LF endings -> converted both new
scripts to CRLF. The check earns its keep.**

validate.py: ALL 14 PASS.

---

### Earlier status (b66): auto-fit flash-card text to fill the card (desktop + Android), with a desktop on/off toggle.

**Desktop (`FlashCardsView.xaml` + `FlashCardsViewModel` + `BoolToStretchConverter`):** each card face
was a centre-aligned StackPanel; now a 3-row Grid (caption / `*` text / image) that FILLS the card, and
the text sits in a `Viewbox` whose `Stretch` binds to `AutoFitText` via `BoolToStretchConverter`
(Uniform = auto-fit scales text to fill the `*` row without clipping; None = manual CardFontSize).
`StretchDirection=Both`, inner TextBlock `MaxWidth=640` so long text wraps before scaling. New setting
`QuizSettings.FlashCardAutoFitText` (default true, nullable-safe for old files). VM: `AutoFitText`
(persisted), `ToggleAutoFitCommand`, `ManualSizingEnabled`, `AutoFitLabel`; the -/+ stepper CanExecute
and the %/label `IsEnabled` now gate on `!AutoFitText`. Footer gains an "Auto-fit: On/Off" button.

**Android (`StudyCardsPage.xaml` + player `StudyCardsViewModel`):** MAUI has no Viewbox-for-text, so
`FaceFontSize` is a length-bucketed heuristic (<=12 ->40 ... >400 ->15), monotone + clamped, bound to
the face Label's FontSize; the existing ScrollView stays as the no-clip safety net. Raised in
RaiseFaceChanged (so it updates on flip + move). Proven in
`tools/port/flashcard_autofit_port.py` (monotone, clamped, edges).

**[NOTE] auto-fit is NOT a travelling setting on Android:** `QuizDocument` carries no `QuizSettings`
(settings are app-level, not saved in the .qbx), so the desktop toggle can't reach the player via the
document. Android therefore auto-fits ALWAYS (the default behaviour the user wants). A per-device toggle
on the player is possible later if J wants parity with the desktop on/off.

validate.py: ALL 14 PASS.

---

### Earlier status (b65): manual correction entry in Spell Check (editable suggestion box; Replace works with no suggestions).

**Spell Check manual entry (`SpellCheckViewModel` + `SpellCheckWindow.xaml`):** the suggestion
`ComboBox` is now `IsEditable="True"`; its `Text` binds to a new `SpellIssueRowViewModel.Correction`
(`UpdateSourceTrigger=PropertyChanged`), initialised to the top suggestion. Picking a suggestion still
works (`SelectedSuggestion` setter mirrors into `Correction`); typing a custom fix works too. `Replace`
now uses `Correction.Trim()` instead of `SelectedSuggestion`. `CanReplace` = `Replaceable &&
Correction non-blank && Correction != Word` -- so Replace enables for a user-typed fix EVEN WHEN there
were zero suggestions (the old gate required a built-in suggestion). Non-replaceable description rows
stay non-replaceable. No test change (Tests can't ref the WPF App VM; the engine tests are untouched);
rule is a simple 3-way bool, no port.
**Grammar check:** left as-is (accept/reject/accept-all + explanation already solid). Considered making
the grammar rewrite editable too but that threads through GrammarAccept/Accept-all for little gain vs the
concrete spelling ask; note it as a possible follow-up if J wants it.

validate.py: ALL 14 PASS.

---

### Earlier status (b64): fixed the LOCAL Android build script's false "MAUI workload not installed" and "no compatible JDK" errors, then the wasm-tools (NETSDK1147) workload gap. Script/CI only.

**The bug:** `build-android.ps1`'s workload check only accepted ids `maui-android`/`maui`/`maui-mobile`
(JSON) and a narrow text pattern. On J's machine the workload is installed as `android` (and/or `maui`),
which the modern SDK lists plainly -- so the check failed on a machine that was actually ready.
**The fix:** accept `android`/`maui`/`maui-android`/`maui-mobile`; match an id at the START of any list
row (`(?im)^\s*(android|maui|...)\b`, validated against sample outputs); if the name check is still
inconclusive, probe the Android SDK **pack on disk**
(`%ProgramFiles%\dotnet\packs\Microsoft.Android.Sdk.Windows`) and proceed if present -- the build
verifies the real tooling anyway; on genuine failure, the message now PRINTS the installed workloads it
saw and suggests `dotnet workload install android maui` (plus the `maui-android` alt). Added
`-SkipWorkloadCheck` passthrough to the .bat as `skipworkload`.
**[LESSON] detect a toolchain by the artifact that matters (the SDK pack on disk), not only by a name
that varies across installs/SDK versions/locales; and when you must fail, print what you observed.**

**JDK detection (same b64, second pass -- J's machine then failed on "no compatible JDK"):** broadened
`build-android.ps1` candidate discovery well beyond JAVA_HOME + a couple of paths: now also JDK_HOME;
Android Studio `jbr`/`jre` across ProgramFiles / x86 / LocalAppData / JetBrains Toolbox (incl. one level
deep); Temurin/Zulu/Corretto/Liberica/Microsoft OpenJDK roots matched by folder-name regex (one level
deep, Adoptium nests `jdk-21.0.x-hotspot`); `%LOCALAPPDATA%\Android\jdk`; and `java.exe` resolved off
PATH (following a shim/symlink) to its home. Added a `-JdkHome` param (and `.bat` `jdk=<path>`) that wins,
still version-checked (17-21 window kept -- JDK 25 genuinely fails XA0030). Failure message now gives
three concrete fixes incl. `winget install Microsoft.OpenJDK.21`. Also fixed the cosmetic workload-report
leak that printed header words (`Workload, Installed, Use`) -- the disk-pack branch now reports its real
basis and the text scrape filters header words.
**[NOTE] kept as build 64 per J's request (re-packaged, not a new build number).**

**JDK detection -- the REAL root cause (third b64 pass):** J had THREE valid JDK 21s installed
(two `C:\Program Files\Microsoft\jdk-21.0.13.*-hotspot`, plus Android Studio's JBR) and the script still
said "no compatible JDK". The broadened *search* was never the problem -- the *probe* was. `Get-JdkMajor`
ran `& java -version 2>&1` while the script is under `$ErrorActionPreference='Stop'`; `java -version`
writes to STDERR on success, and under 'Stop' a native command writing to stderr raises a TERMINATING
NativeCommandError -> the try/catch returned $null for EVERY candidate -> "none found", with an empty
"out of range" list (the tell: nothing was readable, not that versions were wrong). Fix: force
`$ErrorActionPreference='Continue'` around the probe, plus two fallbacks that don't launch java at all --
the JDK's `release` file (`JAVA_VERSION="21..."`) and the folder name (`jdk-21...-hotspot`). Verified the
version parse + both fallbacks give 21 for J's exact folders.
**[LESSON] under `$ErrorActionPreference='Stop'`, a native tool writing to stderr ON SUCCESS (java,
git, many CLIs) throws a terminating error. Wrap such probes in EAP='Continue', or capture via
cmd/`2>$null`, or you'll silently treat healthy tools as absent.**

**JDK fix confirmed working (b64.3); then NETSDK1147 (b64.4):** once the JDK was found, the Android
build failed with `NETSDK1147: workloads must be installed: wasm-tools`. The Android-only player never
uses WebAssembly, but the `maui` meta-workload pulls `wasm-tools` into the installed set and the SDK's
resolver demands every piece. Fix for J: `dotnet workload install wasm-tools` (or `dotnet workload
restore QuizBuilder.Player\QuizBuilder.Player.csproj`). Script changes (b64.4): prints `$ScriptVersion`
up front (so a stale `Builds\` copy is obvious -- that was almost certainly why an earlier `-JdkHome`
run still failed); `Get-JdkMajor` unreadable candidates are now surfaced, not silently skipped; the
build output is captured (EAP='Continue' around the `2>&1` capture, same stderr-trap discipline) and
scanned -- `Resolve-KnownBuildError` turns NETSDK1147 into the exact `dotnet workload install <id>` /
`workload restore` remedy. CI `android-build` now also runs `dotnet workload restore <project>` so the
APK job can't hit the same gap.
**[LESSON] installing the `maui` meta-workload implies `wasm-tools` even for Android/iOS-only MAUI
apps; `dotnet workload restore <project>` is the reliable way to get exactly the set a project needs.**

validate.py: ALL 14 PASS (desktop; script/CI changes don't affect it).

---

### Earlier status (b63): built the Android app into an installable APK (CI) and added a guided tour to the Android player.

**Android APK build (`.github/workflows/build.yml`, `android-build` job):** was compile-only; now
`dotnet publish -f net10.0-android -c Debug -p:AndroidPackageFormat=apk`, collects the `*-Signed.apk`
(auto debug keystore -- no secrets), uploads it as artifact `quizbuilder-player-apk`
(`QuizBuilderPlayer.apk`). Debug-signed = fine for sideload/testing; a Play build needs a real
keystore + `-c Release`. **[NOTE] no .NET SDK locally + no Android SDK -> CI is the ONLY place the
player builds or packages; the APK is downloaded from the run's artifacts.**

**Android guided tour (new, native MAUI -- did NOT port the WPF OnboardingKit):**
- `QuizBuilder.Player/ViewModels/GuidedTourViewModel.cs`: CommunityToolkit MVVM. `TourStep` record +
  `PlayerTourContent.Steps` (5 steps, mobile flow: welcome / open / take / study / history). Index +
  Next/Back/Skip `[RelayCommand]`s; `NextLabel` flips to "Done" on the last. First-run gate via
  `Preferences.Default` key `guided_tour_seen_v1` (`MaybeShowOnFirstRun`); `Start()` replays.
- `HomeViewModel`: `Tour` property + `ShowTourCommand`; `Attach()` calls `MaybeShowOnFirstRun()`
  (only when NOT handling an incoming file, so it never covers an import).
- `HomePage.xaml`: wrapped content in a root `Grid`; added a dimmed-scrim overlay bound to
  `Tour.IsVisible` with a step card (Position, Title, Body, Skip/Back/Next), and a "Tour" button in
  the header to replay. Content-only tour (no control highlighting -- fragile on a scrolling mobile
  layout). Uses existing `InverseBool`/`NotEmpty` converters + Card/Title/Body/*Button styles.

**Why native, not a port:** the desktop tour is a 7-step WPF overlay (OnboardingKit) tied to the
tabbed shell; the player is a linear Shell flow with different screens. A faithful port would carry
WPF-isms into MAUI for no gain -- the honest equivalent is a small MAUI overlay with the player's own
steps. Pure view state, so no port/unit test (validate.py is WPF-only; CI android-build compiles it).

**/fast-anything:fast was NOT run** -- that skill ports slow Python/JS hot paths to Rust; irrelevant
to a C#/.NET + MAUI app and this wasn't a profiling task.

validate.py: ALL 14 PASS (desktop). Android verified by CI compile + publish.

---

### Earlier status (b62): section grouping + per-section numbering on Study Cards, plus a "Generate from quiz" action with a 3-way grouping choice.

**Study-card sections (model + service):**
- `StudyCard.SectionName` (new, nullable, no default -> file-format safe; carried by JSON so undo
  snapshots and .qbx round-trip it for free). A NAME, not a quiz-section id, so grouping is
  independent of the quiz's sections (survives quiz edits/section deletes).
- `QuizDocumentService.UpdateStudyCardSection(id, name?)` (normalises blank->null) and
  `GenerateStudyCardsFromQuiz(mode, ownName?)` returning the count added. Back text =
  `AnswerDescriber.Describe(q)` + the explanation when present. Appends, never replaces.
- `StudyCardGenerationMode` enum: KeepQuizSections / OwnSection / NoSections (in IQuizDocumentService.cs).

**UI (`StudyCardsViewModel` + `StudyCardsView.xaml`):**
- Row gains `DisplayNumber` (1-based WITHIN section), `IsSectionStart`, `SectionHeader`, and an
  editable `SectionName`. Parent `Renumber()` walks `Cards` in document order, starts a new group
  (reset numbering, flag header) whenever the section key changes; blank/absent -> "Ungrouped".
  Called after reload/add/remove/move/section-edit. Mirrors
  `tools/port/study_card_sections_port.py` (16 checks).
- `GenerateFromQuizCommand` + `StudyCardGenerationRequest` {Mode, OwnSectionName}.
  `CanGenerateFromQuiz` = quiz has questions.
- New `GenerateCardsDialog` (themed Window, radio options + conditional "own name" box). The
  Section box uses `UpdateSourceTrigger=LostFocus` ON PURPOSE (regroup per-keystroke would be
  jarring) -- this is NOT the check-[14] case, which scopes only QuestionEditorTemplates.xaml.
- Grouping is by CONSECUTIVE run in document order, so a section's cards must sit together; generation
  appends them grouped, and the existing move buttons let the user tidy. (Didn't force a sort on every
  section edit -- that would fight the move feature. If users ask, add an optional "group together" sort.)

**Unaffected by design:** FlashDeck/Flash Cards tab reads only Front/Back/images.

Tests (b62): `StudyCardMutationTests` +7 (section normalise, 3 generate modes, append-not-replace,
empty-quiz no-op); `StudyCardRoundTripTests.AStudyCardsSectionSurvivesSaveAndReopen`.
Port `study_card_sections_port.py`.

validate.py: ALL 14 PASS.

---

### Earlier status (b61): fixed the explanation-entry bug and made explanations reach every take/review surface (past attempts, Android player, exported web quiz).

1. **BUG FIX — explanation text lost on question switch.** b60 shipped the editor field with
   `UpdateSourceTrigger=LostFocus`; switching questions tears the template down before LostFocus
   fires, dropping the last edit. Now `PropertyChanged` (commits per keystroke), matching Prompt/Hint.
   `QuestionEditorTemplates.xaml` line ~97. **New validate.py check [14]** pins Hint+Explanation to
   PropertyChanged so this can't regress (verified: it fails on the b60 binding, passes on the fix).
2. **Explanations persisted into the attempt record.** `AttemptQuestionRecord.Explanation` (new,
   nullable, no default — file-format safe); `AttemptRecordBuilder.ToRecord` copies
   `result.Question.Question.Explanation`. This is the prerequisite that was missing: the Player's
   detail screen reads the RECORD, not the live quiz.
3. **Android player shows it.** `AttemptDetailViewModel.AttemptQuestionRow` exposes
   `Explanation`/`HasExplanation`; `AttemptDetailPage.xaml` renders a SurfaceVariant block per
   question when one was captured. Shown whenever present (a review of a finished sitting), blank-aware.
4. **Exported web quiz shows it.** `WebExportOptions.ShowAnswerExplanations` (from quiz settings);
   `QuizWebExporter` emits `explanation` per question + the option into OPTS, and the results JS
   `explainLine(q)` renders it on wrong-answer and review entries, gated on the flag + non-blank.
   `PublishViewModel` passes `Quiz.ShowAnswerExplanations`.
5. **Guided tour refreshed** (`OnboardingContent.cs`): the Settings/Preview/Study/Reuse steps now
   name explanations, special characters, wrong-answer practice, per-quiz stats, streaks, import template.
   Still 7 steps.

**Desktop note:** the desktop Take tab's history is summary-rows only (no per-question drill-down),
so there's no desktop attempt-detail surface to add explanations to; desktop already shows them LIVE
during a sitting (`TakeQuizWindow`). Persisting the field is what unlocks the Player + web.

Tests (b61): `AttemptHistoryServiceTests.AQuestionsExplanationSurvivesAReload`;
`SequenceQuestionTests.ResultsCaptureTheAuthorsExplanationIntoTheRecord`; three `QuizWebExporterTests`
(model emit + on/off). Port `tools/port/explanation_gating_port.py` unchanged (still valid).

validate.py: ALL **14** PASS.

**[LESSON] a trigger choice IS a data-safety decision in a template that's rebuilt on selection.**
LostFocus + template teardown = silent data loss; editor text fields a user edits then navigates away
from must commit per keystroke. Now enforced by check [14].

---

### Earlier status (b60): answer explanations (J-requested). The code already existed in the working tree but had NEVER been packaged — b58 and b59 both went out without it. b60 was the first build that actually carried it.

**Answer explanations — what's where (all already wired; b60 is the ship + tests):**
- `Core/Models/Question.cs`: `string? Explanation` on the base `Question` (so ALL types have it),
  cloned in `CopyCommonTo`. Plain nullable, no default → old `.qbx`/settings load fine.
- Editor: `QuestionEditorTemplates.xaml` `CommonFieldsTemplate` has an "Answer explanation (optional)"
  multi-line TextBox after Hint — every type's editor includes CommonFields, so every type gets it.
- Setting: `QuizSettings.ShowAnswerExplanations` (default **true**); `SettingsViewModel.ShowAnswerExplanations`;
  `SettingsView.xaml` "After completion" card checkbox.
- Take flow: `TakeQuestionViewModel.ShowExplanation = _explanationsEnabled && IsSubmitted && HasExplanation`
  (`HasExplanation` = not whitespace). `TakeQuizWindow.xaml` shows a SurfaceSunken "Explanation" card
  gated on `ShowExplanation` via `BoolVis`. **A blank explanation shows nothing; types where it doesn't
  fit are just left blank — exactly the "not all types warrant one" ask.**
- Excel: round-trips through `QuizSheetSchema.Explanation` (export + import).

**Why this matters for the ship loop:** a feature can be DONE in the working tree and still never reach
the user if a build is cut before it. b58/b59 did exactly that. **[LESSON] before packaging, diff the
feature against the LAST SHIPPED zip, not just the working tree — `python3 -c` unzip + grep — so an
unshipped feature on disk isn't silently carried as "already done".**

Tests/ports (b60): `tools/port/explanation_gating_port.py` (the enabled&&submitted&&non-blank truth
table, 14 checks); `PackageBackwardCompatTests` gains `AnswerExplanationSurvivesASaveAndLoad` and
`AnOlderFileWithNoExplanationFieldStillLoads`.

validate.py: ALL 13 PASS.

---

### Earlier status (b59): two small follow-ups to b58 (J-requested). No Core changes.

1. **Selected-section count pill now readable.** In `QuizBuilderView.xaml` the section
   count `Border`+`TextBlock` were a fixed `Brush.SelectedOverlay` fill with `Brush.TextSecondary`
   digits — both sink into the primary-filled selected row, so the number vanished. Each now has an
   inline `Style` with a `DataTrigger` on the ancestor `ListBoxItem.IsSelected`: selected → pill
   fill `Brush.OnPrimary`, digits `Brush.Primary` (inverse-of-the-inverse, legible on navy);
   unselected → the original overlay/secondary. Bound to `IsSelected` (not `Selector.IsSelectionActive`)
   so it holds whether or not the list is the focused pane.
2. **"Reset to default symbols" button** (Settings → Special characters). New
   `SettingsViewModel.ResetSpecialCharactersCommand` clears all four `EditorSettings` delta lists
   (`CustomSymbols`, `RemovedDefaultSymbols`, `CustomAutoReplace`, `DisabledDefaultShortcuts`), so
   `EffectiveSymbols()`/`EffectiveAutoReplace()` fall back to the pristine `EditorDefaults` — including
   defaults added in later builds. Deliberately leaves `AutoReplaceEnabled` as the user set it.

**Charmap-paste answer (for the record):** yes — the "Add symbol" box is a plain `TextBox` (no paste
filter, not read-only); `AddSymbol()` takes the pasted string (`.Trim()` only strips surrounding
whitespace) and stores it verbatim. If Charmap hands over a look-alike code point, that exact code point
is stored and still renders thanks to b58's font fallback — but the DEFAULTS palette uses canonical code
points, so inserting from the palette is always the "right" character.

validate.py: ALL 13 PASS. No Core/test changes (b58's `EditorSymbolsTests` still cover the delta model;
reset is just `.Clear()` on those same lists).

---

### Earlier status (b58): special-character support (palette + auto-replace + font fallback) and a Settings section to manage it. Plus build.bat/.gitignore now send the zip to `..\..\archives` so it never gets git-added.

Two problems, both fixed:
1. **"Weird symbol from Charmap" / wrong glyph** = root cause was the themed font lacking the
   glyph (per-glyph fallback never happened) AND Charmap offering look-alike code points. Fixed in
   `Theming/ThemeResourceBuilder.cs`: `WithSymbolFallback(stack)` appends `"Segoe UI Symbol","Segoe UI"`
   (de-duped) to the themed `FontFamily`, so a glyph the themed font lacks resolves via WPF's
   per-glyph fallback instead of rendering as tofu. The palette inserts CANONICAL code points
   (®=U+00AE, ™=U+2122, ©=U+00A9), sidestepping Charmap's look-alikes.
2. **No easy way to insert symbols.** Added BOTH (J asked for both):
   - **Auto-replace** (`Core/Services/AutoReplace.cs`, proven first in `tools/port/auto_replace_port.py`,
     16 checks): `(R)→®`, `(C)→©`, `(TM)→™`, `-->→→`, `...→…`, etc. Fires only at the caret,
     longest matching suffix wins, correct caret math. Wired to editor TextBoxes via the attached
     property `Controls/EditorTextAssist.cs` (`Enabled`), applied once on the shared `EditorTextBox`
     style in `QuestionEditorTemplates.xaml` so ALL editor fields get it. `_suppress` static guard
     prevents TextChanged re-entrancy. `SettingsProvider` set in `App.xaml.cs` after settings load.
   - **Palette:** the `Ω Insert symbol` ToggleButton+Popup above the editor (`QuizBuilderView.xaml`),
     WrapPanel of buttons bound to `QuizBuilderViewModel.SymbolPalette`, each inserts at the last
     focused editor's caret via `EditorTextAssist.InsertIntoLastFocused`.

**Settings / data model (`Core/Interfaces/ISettingsService.cs`):** `AppSettings.Editor` (new
`EditorSettings`) stores only DELTAS against `EditorDefaults` — `CustomSymbols`,
`RemovedDefaultSymbols`, `CustomAutoReplace`, `DisabledDefaultShortcuts`, `AutoReplaceEnabled`.
`EffectiveSymbols()` = defaults minus removed + custom (distinct); `EffectiveAutoReplace()` =
defaults minus disabled, merged with custom (custom wins). **Why deltas:** new built-in defaults
still reach existing users, and an old settings.json with no `editor` block loads fine (plain
get/set + defaults, never `required`). Settings UI in `SettingsViewModel.cs` + `SettingsView.xaml`
("Special characters" card). **[LESSON] store a managed list as deltas-on-defaults, not a frozen
snapshot, or the user is stuck with whatever defaults existed the day they first changed anything.**

Tests: `QuizBuilder.Tests/EditorSymbolsTests.cs` pins AutoReplace.Apply, EffectiveSymbols/
EffectiveAutoReplace, legacy-settings-load (no editor block), and JSON round-trip.

validate.py: ALL 13 PASS. **[NOTE] no .NET SDK locally — the C# compiles were reasoned through
the port + validate.py; CI is the gate.** The auto-replace + settings-delta LOGIC is covered by
the port and the xUnit tests, so CI's test run is a real check on it, not just a compile.

---

### Earlier status (b57): three Quiz Builder tab UX tweaks (J-requested). No Core changes.
1. **Inverse selection highlight** for the Section and Question lists. Both ListBoxes had
   NO `ItemContainerStyle`, so selection used WPF's pale default that dims on blur. Added a
   shared `ListRowSelectable` `ItemContainerStyle` in `QuizBuilderView.xaml`: selected row =
   `Brush.Primary` fill + on-primary text; when the list isn't the active selector
   (`Selector.IsSelectionActive=False`) the same fill drops to 0.55 opacity (muted but still
   clearly selected); unselected hover = `Brush.HoverOverlay`.
2. **Text flip mechanism:** the selected trigger sets inherited `TextElement.Foreground` =
   `Brush.OnPrimary` on the row; template `TextBlock`s that had explicit `Foreground` were
   changed to inherit (number, prompt). A `TextBox` (section title) and the type-label can't
   inherit `TextElement.Foreground`, so they bind `Foreground` to the ancestor `ListBoxItem`'s
   Foreground (which the trigger flips). Type-label keeps a 0.75 opacity to stay subdued.
3. **Question numbers:** `QuestionRowViewModel.DisplayNumber` (new, 1-based) assigned in
   `RebuildQuestions` (the single choke point for list order — add/remove/duplicate/drag/section
   switch all route through it, so numbers stay correct after any reorder). Shown as its own
   bold run before the prompt (`StringFormat='{}{0}. '`) so only the prompt ellipsises.

validate.py: ALL 13 PASS. **[NOTE] no .NET SDK locally, so the selection visuals were reasoned
through, not run: `TextElement.Foreground` is an inherited attached prop set on the templated
ListBoxItem, so it reaches ContentPresenter TextBlocks that don't set their own Foreground —
the standard WPF idiom. If anything renders unreadable on the navy row, the suspect is a child
with a hard-coded Foreground that should bind to the ancestor instead.** Drag grip + count pill
keep their own colours (minor dim on the selected row, acceptable).

---

### Earlier status (b56): fixed a STARTUP CRASH that shipped in b54 and survived through b55.
The app failed to launch at all — no window, nothing in the Windows event log, exit code
`0xE0434352` (unhandled managed exception). Diagnosed live over the device bridge by
capturing the exe's stderr: `XamlParseException: Cannot find resource named 'Hint'` thrown
from `ReviewView.InitializeComponent()` during startup (the shell builds every tab, so one
bad view kills the app before any window shows).

**Root cause:** `Hint`/`Heading`/`Card` are PER-VIEW LOCAL styles — every tab defines its own
in `<UserControl.Resources>`. The b54 study-streak panel added `{StaticResource Hint}` to
`ReviewView.xaml`, which never defined it. `StaticResource` resolves at PARSE time and THROWS
on a missing key (unlike `DynamicResource`, which is silent). It compiles clean and no Core
test constructs a WPF view, so neither the compiler, validate.py, nor CI caught it — only a
real launch does. **[LESSON] a view using `{StaticResource X}` must define X locally or merge
a dictionary that does; these are per-view, NOT global.**

**Fixes in b56:**
- `ReviewView.xaml`: added the `Card`/`Heading`/`Hint` styles to its resources, copied verbatim
  from `TakeView` (only `Hint` was referenced, but all three added for parity).
- `App.xaml.cs`: added global `AppDomain.UnhandledException` + `DispatcherUnhandledException`
  handlers (`LogCrash`) that write the full exception to `crash.log` beside the exe and show a
  MessageBox — so a startup failure is never again silent. (`System.IO.*` fully qualified per
  house rule.)
- `tools/validate.py`: NEW check [13] — every `{StaticResource Key}` style ref in a view must
  resolve to an `x:Key` in that file or a merged dictionary (resolves both `pack://` and
  `/Asm;component/` URIs). This check fails on the exact b55 bug and now gates every build.

validate.py: ALL 13 CHECKS PASS. **Note for the future: CI publishes but never RUNS the exe, so
a startup crash is invisible to CI — validate.py [13] is now the gate for this class.**

---

### Earlier status (b55): CODE-REVIEW HARDENING pass — no new user features. Nine findings
from a full review, logic proven in `tools/port/b55_review_fixes_port.py` (18 checks) first.

**What shipped in b55:**
- **New `QuizBuilder.Core/Services/AtomicFile.cs`** — the one place for crash-safe writes
  and bounded copies, replacing three hand-rolled (and subtly wrong) copies.
  `Write`/`WriteAsync(path, writeToTemp)` → prefers `File.Replace` (atomic on NTFS), falls
  back on FAT32/removable to **rename-old-aside → move-new-in → delete-old**, which (unlike
  the old `Delete`+`Move`) never leaves the target absent for an instant. `RecoverIfInterrupted`
  promotes a leftover `.bak` on next launch. `CopyBoundedAsync` caps bytes actually read.
- **C2 (data-loss window) fixed everywhere** — `QuizPackageService.SaveAsync`,
  `SettingsService.Save`, `StudyActivityStore.Persist` all route through `AtomicFile` now.
  `SettingsService.Load` calls `RecoverIfInterrupted` first. **[LESSON] `Delete(target)` then
  `Move(temp,target)` has a crash window that destroys the file the temp was protecting —
  always rename the old aside and delete it LAST.**
- **C1 (zip-bomb) fixed** — `ZipArchiveEntry.Length` is the archive's self-declared size and
  can lie, so the real cap is on bytes decompressed: `QuizPackageService` image + JSON reads
  go through `CopyBoundedAsync`; `ExcelImporter` XML parts go through a bounded `LoadBoundedXml`,
  CSV via an up-front size check (`MaxPartBytes` = 64 MiB). **[LESSON] never size-check an
  untrusted zip entry by its declared Length — bound the actual read.**
- **F1** — `QuizGrader.ScoreMatching` now grades only pairs with a non-blank `Right` (the ones
  the compiler actually offers), so a blank pair can't make 100% unreachable.
- **F3** — short-answer `Matches` adds two SAFE normalizations (Unicode NFC + collapse internal
  whitespace/trim) that can only help a correct answer; case sensitivity still per-question.
- **F2** — `AutoSaveService.Dispose` waits on the in-flight timer callback (`Timer.Dispose(WaitHandle)`)
  before disposing the semaphore, closing an `ObjectDisposedException`-on-timer-thread race.
- **F4** — `GitHubService` rethrows a genuine caller cancellation instead of reporting it as a timeout.
- **Optimizations** — image content-hash widened 16→32 hex chars (128-bit; old files' 16-char
  paths are read/re-saved verbatim, so no migration); `QuizCompiler` random question SELECTION
  switched from biased `OrderBy(rng.Next())` to a partial Fisher-Yates (`TakeRandom`), matching
  the shuffle the rest of the file already uses (seed reproducibility preserved).
- **Tests:** `QuizBuilder.Tests/ReviewFixesB55Tests.cs` — matching blank-Right winnable/zero,
  NFC + whitespace + case for short answers + wrong-answer safety, AtomicFile replace/create/
  throw-leaves-original/recover/bounded-copy, a real zip-bomb `.qbx` entry skipped, save→load
  round-trip over the new atomic path.

**Not broken:** existing image-path tests use literal paths (not `AddImage`'s hash), and compiler
tests assert counts + seed-reproducibility (not absolute identities), so the hash-width and
selection-algorithm changes leave them green. validate.py: ALL 12 PASS. **CI is the real gate.**

---

### Earlier status (b54): STUDY STREAKS + REVIEW CALENDAR (desktop). Core-first: the
streak math was proven in `tools/port/study_streak_port.py` (20 checks) before C#.
**Scope [J-confirmed]: DESKTOP now, Android follow-up.** **[DESIGN, decided — J
delegated]** a "study day" = ANY review activity that day (an SR card review OR a
quiz sitting), so showing up in any form keeps the streak. Display = calendar
heatmap + current/longest counters.

**The data problem this solved:** `ReviewState` keeps only each card's LAST review
day (overwritten every review) — it CANNOT reconstruct which days you studied. Quiz
attempts DO carry full timestamps (attempt history). So reviews needed a new log;
attempts come free.

**What shipped in b54:**
- **`IStudyActivityStore` / `StudyActivityStore` (Core, new).** Append-only log of the
  distinct LOCAL days review happened. Stores ISO date strings ("yyyy-MM-dd") in
  `study-activity.json` beside the app (personal state, never in .qbx), same
  load-once/rewrite/corrupt-tolerant pattern as `ReviewProgressStore`. Day strings
  (not serialised `DateOnly`) for the same unambiguous-file-format reason as the
  attempt record's seconds. `RecordToday`/`RecordDay`/`AllDays`/`Clear` + event.
  Registered in `CoreServiceRegistration`.
- **`StudyStreakService` (Core, static) + `StreakSummary`/`CalendarCell`.** Pure date
  math over the union of activity days. **Current streak** = consecutive days ending
  at today, with the GRACE rule (anchor at today if studied today, else yesterday,
  else 0 — so a live streak isn't "broken" at 9am before you've studied). **Longest**
  = longest run anywhere. **MonthCells** = per-day heatmap counts + current-streak
  flags. All proven in the port.
- **`AttemptHistoryService.AllAttempts()` (+ interface).** Every attempt across all
  quizzes, newest first — streaks are GLOBAL, not per-quiz.
- **Local-day bucketing [LESSON].** Streaks live in the user's calendar, not UTC (the
  existing SM-2 day index is UTC and stays that way for SCHEDULING — untouched). SR
  reviews are recorded at the UI with `DateOnly.FromDateTime(DateTime.Now)` (local);
  attempts are bucketed `record.TakenAt.ToLocalTime()`. An 11pm session lands on the
  right day.
- **Desktop UI (Review tab):** `ReviewViewModel` gained `IStudyActivityStore` +
  `IAttemptHistoryService`; `Grade()` now calls `_activity.RecordToday()` after a
  grade (quiz days need NO hook — read from attempt history at display time);
  `RefreshStreak()` unions both sources and exposes `CurrentStreakText`/
  `LongestStreakText`/`HasStreak`/`CalendarItems`/`CalendarMonthLabel`. New
  `CalendarItemViewModel` carries per-square fill opacity (3 intensity steps),
  today/blank flags and a tooltip, with weekday-aligned lead-in blanks. `ReviewView.xaml`
  got a 4th grid row: a streak card (two counters + a 7-col UniformGrid heatmap using
  `Brush.Accent` fills by opacity, today ringed), gated on `HasStreak`. VM is
  DI-resolved so no code-behind ctor change.
- **Tests:** `QuizBuilder.Tests/StudyStreakTests.cs` — current streak (today, grace,
  broken, gap, empty), longest (run pick, single, empty), summarize (dup-day collapse,
  longest>=current, empty), month cells (span, counts, streak flags, empty day),
  current-streak-days grace anchor, and the store (distinct round-trip, clear persists,
  corrupt tolerance, malformed-date skip, change-event only on real change).

validate.py: ALL 12 PASS (ItemsSource count 54 — the new CalendarItems binding). **CI
is the real gate.** Watch core-tests + app-build.

**ANDROID FOLLOW-UP (growing):** per b53, port stats + wrong-answers to the Player;
now also the streak/calendar — `StudyStreakService` + `IStudyActivityStore` are shared
Core, so the Player needs the same `RecordToday()` hook on its review-grade path plus a
compact streak view. The Player already has attempt history for the quiz-day half.

**b53 added PRACTICE WRONG ANSWERS + PER-QUIZ STATISTICS (desktop).**
Core-first: the selection rule and stats aggregates were proven in
`tools/port/wrong_answers_stats_port.py` (24 checks) before any C#.
**[DESIGN, decided — J delegated the choice]** wrong-set rule = "still wrong on
your MOST RECENT attempt" (a question you later got right drops out, so the set
shrinks as you improve); practice runs as a REAL gradeable sitting (reuses the
whole Take+grade+record pipeline), so the practice attempt updates the set.
**Scope [J-confirmed]: DESKTOP now, Android in a follow-up** — both features read
the same `AttemptHistoryService` the Player also has, so the port to mobile later
is additive.

**What shipped in b53:**
- **`AttemptQuestionRecord.QuestionId` (new, non-required Guid)** + populated in
  `AttemptRecordBuilder.ToRecord` from `result.Question.Question.Id`. Lets a stored
  record map back to the live question even after its prompt is edited. Legacy
  records (no id → `Guid.Empty`) fall back to a prompt-text match. **File-format
  rule honoured:** plain get/set default, never `required`, so older `history.json`
  still loads (test pins this with a hand-written camelCase legacy file — note the
  serializer is `JsonNamingPolicy.CamelCase`, case-SENSITIVE, so legacy JSON must be
  camelCase).
- **`WrongAnswerSelector` (Core, static).** `SelectWrongQuestions(quiz, attempts)`
  → live `Question`s whose MOST RECENT verdict (by `TakenAt`, not list order) is
  `IsCorrect == false`. Null verdict (essay/needs-review) is EXCLUDED. Id match
  preferred, prompt fallback for legacy. Returns in quiz display order.
- **`QuizStatisticsService` (Core, static) + `QuizStatistics`/`QuestionDifficulty`.**
  Attempt count, graded count, average/best/latest %, pass/fail, average seconds,
  hardest-questions (miss RATE desc, then misses, then prompt; essays never counted),
  and a percentage trend. All-essay attempts contribute no percentage.
- **Desktop UI (Take tab):** `TakeViewModel` gained `CompileWrongAnswersPaper()`
  (builds a transient one-section `QuizDocument` of CLONED missed questions, keeps
  the real `QuizId` so history stays unified, compiles through the SAME
  `IQuizCompiler`), `WrongAnswerCount`/`CanPracticeWrong`/`PracticeWrongLabel`, and
  pre-formatted `Stat*Text` + `HardestQuestions` (new `HardestQuestionViewModel`).
  `Refresh()` recomputes both over `_history.ForQuiz(id)`. `TakeView.xaml`: a
  "Practice wrong answers" button beside Start (label carries the count, disabled at
  zero) wired to `OnPracticeWrongClick` → existing `RunSitting`; a Statistics card
  (UniformGrid of stat tiles + hardest-questions list), both gated on
  `HasStatistics`. **[LESSON applied] named `QuizDocument`/`Section` in the VM →
  added `using QuizBuilder.Core.Models;` (was absent; the file only used the type
  via the interface before).** Both services are static → no DI change.
- **Tests:** `QuizBuilder.Tests/WrongAnswersAndStatsTests.cs` — selector (recent
  verdict wins, unsorted input, non-gradeable excluded, legacy prompt match, id
  survives prompt edit, deleted question excluded, empty, quiz order), stats
  (aggregates, essays out of hardest, all-essay no %, miss-rate ordering, empty),
  QuestionId round-trips through history.json, legacy file without questionId loads.

validate.py: ALL 12 PASS (incl. the new HardestQuestions ItemsSource binding). **CI
is the real gate** (no .NET SDK in the authoring env). Watch core-tests + app-build.

**ANDROID FOLLOW-UP (not done):** port `WrongAnswerSelector`/`QuizStatisticsService`
use into the Player — a compact stats view on/near its History tab and a "practice
wrong answers" take-side entry from its local history. Core logic is already shared.

**b52 was a one-line TEST fix to b50.** b50 made the importer accept CSV,
so a non-ZIP file is now read as CSV instead of being rejected as "not a valid .xlsx".
The existing `ExcelImporterTests.AFileThatIsNotAZipFailsWithAUsefulMessage` (in
`ExcelExporterTests.cs`, ~line 823) still asserted the `.xlsx` wording and failed at
RUNTIME (compile was green — this was a `dotnet test` failure, not a build one). Junk
text now parses as a one-cell CSV with no Type/Prompt column and fails with "...no Type
or Prompt column. Download an import template...". Updated the assertion to
`Contains("Type or Prompt", …)` — still proves a junk file fails usefully. **[LESSON]
Adding CSV accept-path changed the error for ALL non-ZIP input; an existing importer
test pinned the old message. When you widen what an importer accepts, grep existing
tests for the old rejection wording.** b50's own run confirmed everything else green:
`ImportTemplateTests` all passed, Build ✓. **CI is the real gate.**

**b51 was a one-line build fix to b50:** `ImportTemplateTests.cs` was missing
`using QuizBuilder.Core.Interfaces;`, where `ImportResult` lives — its helper methods
return `ImportResult`, so `core-tests` failed to compile (CS0246). Added the using
(now matches `ExcelExporterTests`' using set). **[LESSON] `ImportResult` is in
`QuizBuilder.Core.Interfaces`, not `.Services` — a new test touching import results
needs that using. validate.py can't catch a missing namespace, only the compiler can.**

**b50 adds the IMPORT TEMPLATE feature + CSV import.** Core-first: the
risk (RFC-4180 CSV quoting) was proven in `tools/port/csv_import_template_port.py`
before any C#. **[DESIGN, J-confirmed]** template is "both" (blank examples +
current quiz pre-filled) and offered in "both" formats (.xlsx + .csv).

**What shipped in b50:**
- **New Core `CsvGrid`** (`Services/CsvGrid.cs`) — a dumb RFC-4180 read/write over
  a grid of strings. Minimal quoting on write (quote iff comma/quote/CR/LF; inner
  quotes doubled; CRLF record separator); a hand state machine on read (quoted
  fields, doubled quotes, embedded commas/newlines, CRLF or lone LF/CR, final row
  with no trailing newline). This exists so the per-column schema is not undone by
  an in-cell delimiter at the file boundary. Proven in the port first.
- **`ExcelImporter` now accepts CSV.** `Read(Stream)` sniffs the first two bytes:
  `PK` → treat as .xlsx (ZIP); anything else → CSV. Both paths normalise to
  `(header-name→col-index, rows of col-index→value)` and feed ONE shared
  `AssembleDocument(...)`, so a question is built identically whichever file it
  came from. CSV reader skips a UTF-8 BOM via `StreamReader(detectEncoding…)`.
  **[NOTE] `PeekIsZip` needs a seekable stream** — the app always hands a
  `MemoryStream`; tests too.
- **New `QuizRowProjector`** (`Services/QuizRowProjector.cs`) — THE single source of
  truth for "which cell does each field go in", by header name. Both the xlsx
  exporter and the CSV template writer call it, killing the recurring "two switches
  disagree" bug class (the exporter's old inlined per-type switch + separate
  `TypeName` switch are GONE; `ExcelExporter.AppendQuestionRow` now calls
  `QuizRowProjector.ToCells`). Points stays a NUMBER cell in xlsx (the writer's loop
  still special-cases it), a string everywhere else.
- **New `ImportTemplateService` + `IImportTemplateService`.** `BuildTemplateDocument`
  = an "Example questions (delete this section)" section with one legal question per
  common type, then a CLONE of the current quiz's non-empty sections (clone =
  never mutate the live doc). `WriteXlsx` hands that doc to the real `ExcelExporter`
  (so it inherits the Guide sheet + column widths, byte-shape-identical to an export).
  `WriteCsv` builds the grid via `QuizRowProjector` + `CsvGrid`, with a UTF-8 BOM so
  Excel opens non-ASCII correctly. Registered in `CoreServiceRegistration`.
- **App wiring:** `PublishViewModel` gets `IImportTemplateService` injected +
  `DownloadImportTemplateAsync(path, asCsv)` (always available, even on an empty
  quiz — the template is most useful BEFORE authoring). `PublishView.xaml.cs`
  `OnDownloadTemplateClick` → SaveFileDialog with `.xlsx`(default)/`.csv` filters;
  FilterIndex (1=xlsx,2=csv) + extension fallback picks the format. Import dialog
  filter widened to accept `*.csv`. New **"Download import template..."** button on
  the Spreadsheet card (always enabled); import button relabelled "Import
  questions..."; card copy mentions CSV + the template.
- **Tests:** `QuizBuilder.Tests/ImportTemplateTests.cs` — CsvGrid adversarial
  round-trip, CSV import (reordered/extra columns, quoted comma stays one field,
  missing-column rejection), template shape (examples + quiz, empty-quiz still
  usable, no mutation), xlsx+csv templates import with ZERO problems, every type
  present, awkward prompt survives, xlsx/csv counts agree.

validate.py: ALL 12 CHECKS PASS. **CI is the real gate** (no .NET SDK in the authoring
env — expected; same as every prior build). Watch core-tests + app-build; android/ios
unaffected (Core change is additive + compiles — the importer refactor keeps the same
public surface). **[LESSON reinforced] CSV parsing is the ONE risk in a "just writes a
file" feature — port it first.**

---

### Earlier status (b49): made `ios-build` CI non-blocking (`continue-on-error: true`).
Root cause of the red iOS job is now CONFIRMED from the log — NOT our code: the
macOS runner's .NET-for-iOS workload updated to 27.x which requires Xcode 27.0, but
the runner ships Xcode 26.6 (`Xamarin.Shared.Sdk.targets(2998,3)`). Pure
runner/toolchain drift. core-tests + app-build + android-build were all GREEN on b48,
confirming crash recovery compiles and the CS0103 fix worked. The iOS job is a
compile canary only (real iOS builds are Mac-side), so it now reports without failing
the whole run; the three real gates stay blocking. If iOS CI is wanted green again
later: pin Xcode on the runner, or pin the iOS workload band to match — deferred.
**b48 is a one-line build fix to b47.** b47's `CrashRecoveryCoordinator`
wrote a bare `Path.GetFileName`, but this App project does NOT have `System.IO` in
implicit usings (the WPF markup-compile temp project `*_wpftmp` drops it) — existing
App code fully-qualifies `System.IO.*` as the house style, which b47 didn't follow.
CS0103 killed `app-build`. **Fix:** fully-qualified to `System.IO.Path.GetFileName`
(matching GitHubView/StudyCardsView). **[LESSON] In QuizBuilder.App, fully-qualify
`System.IO.*` — do not rely on an implicit `using System.IO`; balance/validate checks
can't catch a missing namespace, only the compiler can.** **[iOS NOTE] The `ios-build`
job also went red on b47, but that is NOT from this code** — iOS builds only
Player+Core, b47 touched only Core/App/Tests, and `core-tests` (same Core) was GREEN.
Most likely macOS-runner SDK/workload drift (SDK 10.0.302→303, `rollForward:
latestFeature`). Needs the ios-build log to confirm; flagged for J, not fixed here.
**b47 adds CRASH RECOVERY (desktop).** Core-first, proven before C#. **[DESIGN, J-confirmed]** full
protection (snapshots never-saved quizzes too) + a Restore/Discard dialog at startup.
**How it works:** the snapshot's mere EXISTENCE at startup is the crash signal — a
clean exit/save deletes it, so a leftover = unclean shutdown. **Atomic write**
(temp file → `File.Move(overwrite:true)`) so a crash mid-write never leaves a torn
snapshot. **Complements autosave** (autosave → real file when one exists; crash
recovery → separate snapshot, also covers the never-saved window where autosave bails
with `NoFilePath`). **Files:** `Models/RecoverySnapshot.cs` (DocumentJson +
OriginalPath + SavedAtUtc); `Interfaces/ICrashRecoveryService.cs` +
`Services/CrashRecoveryService.cs` (atomic snapshot, corrupt-tolerant, keyed file
`recovery-snapshot.json` beside exe via overrideDirectory seam, uses
`SettingsService.JsonOptions`); new `IQuizDocumentService.RestoreRecoveredDocument(doc,
path)` (loads dirty + reattaches path); App `Services/CrashRecoveryCoordinator.cs`
(subscribes DocumentChanged/DirtyStateChanged → capture while dirty / clear on clean;
startup Restore/Discard MessageBox; ClearForCleanExit in App.OnExit). Registered in
Core DI + App DI; wired in App.OnStartup (CheckForRecovery then Start, after window
Show) and OnExit. **[CAUGHT] cross-assembly:** `SettingsService.JsonOptions` is
`internal`, and `InternalsVisibleTo` exposes ONLY to QuizBuilder.Tests, NOT the App —
so the App serializing QuizDocument would NOT compile. Fixed by moving ALL
(de)serialization into Core: added `ICrashRecoveryService.TryRecoverDocument()` →
returns `(QuizDocument, string?)`; the coordinator no longer references
JsonSerializer/JsonOptions at all. **Port:** `tools/port/crash_recovery_port.py`
(8 tests: existence-is-signal, clean-exit-clears, save-clears, path-reattach,
atomic-no-torn-snapshot, corrupt-tolerance, crash-after-restore-covered, discard).
`CrashRecoveryTests.cs` (12 tests). validate 12/12, all ports green, balance clean.
**NOT verified here: WPF compile + runtime — J's** (the MessageBox flow + actual
crash/restart cycle are the device-side check). **Test idea for J:** edit a new
unsaved quiz, kill the app via Task Manager, relaunch → expect the Restore prompt →
Restore → the work is back, dirty. Repeat choosing Discard. Also: save normally,
kill, relaunch → NO prompt (clean save cleared it).
--- prior onboarding status below ---
**b46 incorporates the OnboardingKit**
(a drop-in WPF guided-tour / ⓘ-hints / ❔-legend system from Video Metadata Editor,
shipped as a zip with its own HANDOFF; integrated per that handoff's §2 + §8 prompt).
**What was added:** copied `Onboarding/` into `QuizBuilder.App/` (namespace
`OnboardingKit`, self-contained, no new package refs — SDK auto-includes its
*.xaml/*.cs). `OnboardingSettings` (ShowOnboardingHelpers=true, HasSeenTour=false)
added to Core `AppSettings`; wired via `DelegateOnboardingStore` in App.OnStartup
against `SettingsService`. 7-step tour in `Onboarding/OnboardingContent.cs` grouping
the 12 NavDestinations in workflow order (Welcome · QuizBuilder · Settings · Preview ·
StudyCards · QuestionBank · Help); the tab selector maps a step's int TabIndex →
`(NavDestination)i` → `INavigationService.NavigateTo`. `TourOverlay` (last child of
shell root Grid, ColumnSpan=2, ZIndex 500) + `LegendButton` (sidebar header) in
ShellWindow; `ScheduleAutoStart(Dispatcher)` on shell Loaded. Settings got a "Help &
onboarding" card with the ShowHelpers checkbox; Help got a "▶ Replay guided tour"
button + `LegendList`; ⓘ `HintMarker`s on StudyCards + Review headers (the
questions-vs-study-cards confusion spot) + the Settings onboarding section.
**[KEY ADAPTATION] Theming:** this app has NO static theme dictionary — App.OnStartup
CLEARS `Resources.MergedDictionaries` and installs only the runtime-built dictionary
from `ThemeResourceBuilder`. So the handoff's "merge Onboarding.xaml in App.xaml
before your theme" would be WIPED. Instead `ThemeResourceBuilder.AddOnboarding(d)`
merges Onboarding.xaml into the BUILT dictionary and then aliases the 7 Onb* brushes
to the theme's own Brush.* (Surface/TextPrimary/TextSecondary/Border/Accent/OnAccent/
Scrim) with literal d["..."] assignments — so onboarding colours follow theme
switches, and the literals are visible to validate.py's key check.
**[VALIDATE]** Extended `tools/validate.py` check [5] to also treat Onboarding.xaml's
own x:Key defs as registered (its styles/converters live in that merged dict, not
ThemeResourceBuilder). validate 12/12 green. **NOT verified here: WPF compile +
runtime — J's** (I can't build WPF; the kit's own first-build is also the real
compile check per its handoff, which couldn't compile in its sandbox either). Test
checklist to run on the machine: OnboardingKit HANDOFF §6 (12 items). Also a tiny
earlier-fix note folded in: StudyCardsPage mobile title already "Flash cards".
--- prior iOS status below ---
**b44 (iOS scaffolding) — ALL FOUR CI JOBS GREEN, including the new
`ios-build` on macOS: iOS compiles.** The conditional-iOS-TFM design worked —
android-build was unaffected. iOS is now compile-verified by CI; remaining iOS work
is the Mac-side visual/safe-area polish + signing for a real device.
**b45 is a data-only fix: corrected changelog dates.** Builds 32–44 had all been
stamped "2026-08-04" (I'd been copying the date string forward each build instead of
using the real date). Pulled the true commit dates from `git log` and set each:
b32–33=08-04, b34–38=08-05, b39–42=08-06, b43=08-07, b44–45=08-09. Now monotonic and
accurate. **[LESSON] The changelog date is hand-typed (no automation) — READ THE REAL
DATE each build (`date +%Y-%m-%d`), do not copy the previous entry's string.** Can't
easily add a test guard: HelpViewModel is in the WPF project, which the test project
can't reference (only VersionInfo is testable). **Verified:** validate 12/12, 65
entries, balanced, exactly 2 remaining 08-04 (correct: b32/33). **iOS next:** build +
run on J's Mac (visual polish, native-control pass, signing). Pending housekeeping:
`.gitignore` still has no `*.zip` rule; the 66 MB zip remains in git history (optional
purge).
**Key safety design:** the iOS TFM is CONDITIONAL on building on macOS —
`<TargetFrameworks>net10.0-android</TargetFrameworks>` unconditionally, plus
`<TargetFrameworks Condition="$([MSBuild]::IsOSPlatform('osx'))">net10.0-android;net10.0-ios</TargetFrameworks>`.
So Windows/CI-Android see the IDENTICAL Android-only project as before (restore/build
never touch iOS, which would fail without the Apple workload); a Mac picks up both
automatically. **Files added (Platforms/iOS/):** `PlatformUri.iOS.cs` (the
structurally-required partial impl — iOS has no ContentResolver, opens file:// or
plain paths directly), `AppDelegate.cs` (MauiUIApplicationDelegate → CreateMauiApp,
mirrors Android MainApplication), `Program.cs` (UIApplication.Main entry),
`Info.plist` (app identity + .qbx document-type registration via
UTImportedTypeDeclarations + CFBundleDocumentTypes — the iOS equivalent of Android's
intent filters; NO XSAppIconAssets, MAUI generates the icon catalog from the shared
MauiIcon). iOS floor 15.0. **NEW CI JOB `ios-build`** on `macos-latest` — installs
ios+android+maui workloads, `dotnet build -f net10.0-ios` Debug (simulator, no
signing). This is the FIRST automated iOS verification; it compiles the scaffolding
on every push. **VERIFIED here:** plist well-formed, workflow valid YAML, partial
signature matches, validate 12/12. **NOT verified here (Mac/CI-only):** actual iOS
compile + device run — but the new macOS CI job now covers compile. **iOS caveat
stands:** build/sign/run to a real device is Mac-only; the layout will need a
safe-area/native-control polish pass once seen on a real iPhone. Also did a tiny
label fix: StudyCardsPage title "Study cards" → "Flash cards" to match the button.
**Next: watch the new ios-build CI job's first run — if it's red, the error points to
the scaffolding fix. Then device testing on J's Mac.**
**[DECISION] SM-2** (classic Anki-style algorithm), chosen over Leitner because its
per-card ease is the proven standard and the complexity hides entirely in Core
behind a friendly 4-button grade (Again/Hard/Good/Easy → quality 2/3/4/5; Again is
a lapse). **[DECISION] Review state lives in a SEPARATE per-user local store, NOT
the .qbx** — progress is personal, has a different lifecycle than shared content,
and keeping it out means no format bump (stays v3) and a shared quiz never carries
one person's history. Mirrors the `PausedAttemptService` persistence pattern.
**Delivered (all in Core, all tested):** `ReviewState` model + `ReviewGrade` enum
(Models/ReviewState.cs); `Sm2Scheduler` (Services/Sm2Scheduler.cs — pure, mirrors
`tools/port/sm2_scheduler_port.py`); `IReviewProgressStore` +
`ReviewProgressStore` (JSON file, keyed by quiz+card, corrupt-file-tolerant);
`ReviewSession` (due-queue + grade-and-persist, seeds new cards as due). Registered
in DI. `SpacedRepetitionTests` covers scheduler (1→6→I*EF, ease drift + 1.3 floor,
lapse lowers ease, due arithmetic, queue order), store round-trip/scope/clear/
corrupt-tolerance, and session due-count/grade/unknown-id.
**[PORT NOTE] The port caught a real design bug**: my first lapse branch disagreed
with its own test on whether EF is preserved; resolved to classic SM-2 (lapse
LOWERS ease). **Verified here:** validate 12/12, all ports green, xUnit
anti-patterns clean, Assert forms match existing usage, balance clean. **Not here:**
runtime (but this is pure Core, so CI's `core-tests` fully exercises it).
**Next builds:** (1) desktop review UI (a study screen with the 4 grade buttons +
due count), (2) mobile review UI. Then iOS scaffolding if a Mac path appears.
**b31 adds the Claude provider — the AI grammar review is now FEATURE-COMPLETE.**
A `DispatchingGrammarProvider` reads the active `AiProvider` from settings and
routes each check to the local-endpoint or Claude transport; both share the Core
`GrammarReviewEngine`. Claude uses the Messages API (`x-api-key` +
`anthropic-version: 2023-06-01` headers, top-level `system`, `content[0].text`
reply), key from the DPAPI-protected `GetAiReviewKey()`. App-only change; Core
untouched (671 tests). **Runtime checks still open (need a live provider):** point
the feature at Ollama (local) and/or enter a Claude key and run a real check — the
transport shapes are matched from docs/patterns but a live call is the confirmation.
The whole spell-check + AI-grammar arc (b19–b31) is now done pending that runtime
verification.
Decided: one active provider at a time (not simultaneous); privacy-first ordering
(Local before Claude); AI scope will be section / study-cards / whole-quiz; apply
flow is one-by-one accept/reject plus accept-all, all routed through undo; AI input
reuses the description HTML-strip so tags never reach the model.

This document exists so a new chat can resume without re-reading the whole
history. Read the BUILD STATUS block immediately below, then §0 for what shipped,
then the rest as reference.

---

## BUILD STATUS & COMMANDS (quick reference)

### Last successful build of each target
| Target | Last confirmed-green build | How it was confirmed |
|---|---|---|
| **Desktop (WPF, `QuizBuilder.App`)** | **v0.26.0 build 17** | CI `app-build` job (Windows, self-contained single-file publish) green on every push through b17. Locally confirmed via `.\build.bat` at b14 (612/612 tests, exe produced); b15–17 are desktop-neutral or Core-safe and stay green in CI. |
| **Android player (MAUI, `QuizBuilder.Player`)** | **v0.26.0 build 17** | CI `android-build` job (Windows, JDK 21, `dotnet workload install android maui`, Debug build) green on every push since it was added in b13. Maintainer has also run it **on-device (emulator)** through the tier-1 features + library. |
| **Core (`QuizBuilder.Core`)** | **b19 green (621/621, `DocumentTextInventory` tests passed on CI); b20 adds `SpellReviewEngineTests`, expected green** | CI `core-tests` (Ubuntu, xUnit). b19 confirmed green. b20 adds `SpellReviewEngine` + contracts + tests (~15 more facts); the App-side Hunspell wrapper is NOT tested here (App-only). Core multi-targeted `net8.0;net10.0`; player consumes net10. |

CI = `.github/workflows/build.yml`, **three jobs, all green, no annotations**:
`core-tests` (Ubuntu) → `app-build` (Windows) and `android-build` (Windows), the
latter two both `needs: core-tests`. All actions pinned to `@v5`.

### Building the DESKTOP app — `build.bat`
Run from the repo root on Windows (PowerShell or cmd):
```
.\build.bat                 Build + test + publish a self-contained single-file exe,
                            then prompt to launch. Output: publish\QuizBuilder v<ver>.exe
                            and a QuizBuilder v<ver>.zip (the exe only).
.\build.bat --no-test       Build + publish, skip the xUnit run.
.\build.bat --no-publish    Build + test only (no exe, no zip).
.\build.bat --quiet         Don't prompt to launch at the end.
```
Five stages: (1) clean — preserves the user's `settings.json` and any `.qbx`
saved beside the exe; (2) build; (3) test; (4) publish single-file; (5) package —
**zips only the current build's exe** (b16: immune to a locked leftover exe and
never ships the user's settings). If the exe is locked (the app is running),
close it first. Needs a .NET 10 SDK (it warns but proceeds; the projects still
target net8.0 for the desktop).

### Building the ANDROID app — `build-android.bat` (wraps `build-android.ps1`)
Run from the repo root on Windows. Flags combine in any order:
```
build-android.bat                         Debug APK; prints the .apk path, no install.
build-android.bat launch                  Debug APK → install → launch on the device.
build-android.bat launch device=emulator-5554   ...target a specific adb device.
build-android.bat install                 Debug APK → adb-install it.
build-android.bat release                 Release APK + AAB (needs QB_KEYSTORE* env vars).
build-android.bat release install         Release, then install.
build-android.bat clean                   Clean first, then Debug build.
```
`launch` implies `install`; `device=<serial>` targets one device when several are
connected. The script probes installed JDKs and picks one in the Android-SDK-
supported range **17–21** (b9: a too-new JDK like 25 is rejected with a clear
"install JDK 21" message — that was a real blocker; the maintainer installed
Microsoft OpenJDK 21). The APK lands under
`QuizBuilder.Player/bin/{Debug|Release}/net10.0-android/` (NOT committed; `bin/`
is gitignored).

### Publishing the APK for download (+ desktop QR)
`build-android.bat release` → go to the repo's **Releases** on github.com → draft
a release, tag it (e.g. `v0.26.0`), upload the `.apk` as an asset → copy the asset
URL (`…/releases/download/<tag>/<file>.apk`) → paste it into the desktop app's
**GitHub tab → APK download link**, which renders a scannable QR live (b8). The
link persists in desktop settings; it is **not** written into any `.qbx`.

### Validation gate — `tools/validate.py`
```
py tools/validate.py        12 static checks; must pass before any delivery.
```

### Git workflow (per build)
Push-first: commit → push → wait for green CI (`gh run watch`) → then build
locally. Zips are gitignored (`*.zip`) so `git add -A` stages source only.
```
git add -A
git commit -m "v0.26.0 build <N>: <summary>"
git push origin main
```

---

## 0. CURRENT STATE & RECENT WINS (read this first)

### What has shipped (builds 3–14) — all confirmed building; mobile confirmed on-device
Everything below is built, validated (validate.py 12/12), and — because the
Android CI job now compiles the player on every push — confirmed to compile in a
clean environment, not just locally. The maintainer has also run the player
on-device. Verification level is no longer a caveat.

- **b3 — CI test-isolation fix (the real one).** The DPAPI flake is fixed
  deterministically by putting every test that mutates the global
  `ProtectedDataShim` delegates into one xUnit collection
  (`ProtectedDataShimCollection`), so `TokenProtectorTests` and
  `MobileReadPathContractTests` never run in parallel. Root cause was parallelism
  (collection = unit of parallelization), NOT ordering. Supersedes the two
  candidate fixes the old §13 note suggested; do not "skip off-Windows".
- **b3 — Android script gained `-Launch` and `-Device`.** `build-android.bat
  launch` installs+launches; `device=<serial>` targets one adb device.
- **b4 — Study Cards review (mobile).** Flip through the quiz via Core's
  FlashDeck; source toggle (Questions/Study cards/Both); shuffle. Home button.
- **b5 — Attempt history (mobile).** Finished attempts saved to history.json in
  the sandbox (storage-path blocker resolved via the overrideDirectory seam →
  FileSystem.AppDataDirectory). List + per-question detail; swipe-delete; clear-all.
- **b6 — Pause/resume (mobile).** "Pause & save" snapshots the exact paper +
  answers to paused-attempts.json; Home lists paused sittings to resume; back
  button offers Pause/Leave/Keep (three-way).
- **b9 — Android build script JDK fix.** Probes each JDK's version and picks one
  in the Android-SDK-supported range (17–21), skipping too-new JDKs (the XA0030
  error on JDK 25). Prints a clear "install JDK 21" message if none compatible.
  (Resolved a real blocker: the maintainer's Android Studio bundled JDK 25.)
- **b8 — APK download QR (desktop GitHub tab).** Paste an APK link → a QR renders
  live (QRCoder, PngByteQRCode renderer, no System.Drawing dep); copy-link and
  save-image. The link persists in desktop settings (NOT in the .qbx).
- **b10 — Three mobile fixes.** (1) Quiz description renders as readable text, not
  raw HTML (HtmlToText converter). (2) Paused attempts individually deletable
  (trash button). (3) History + paused scoped per taker by normalized email
  (case/space-insensitive); legacy records with no identity show to everyone so
  nothing vanishes. Core: AttemptRecord/PausedAttempt gained TakerEmailKey +
  TakerName; ForQuizAndTaker queries; TakerKey helper.
- **b11 — Import cleanup** (later superseded by b12's library).
- **b12 — Quiz library (option C).** Player is no longer single-load: after
  identity, a Library screen lists kept quizzes (QuizLibraryService + library.json
  index, files stored as quiz_<id>.qbx). Tap to open, Choose file to import, trash
  to delete with a keep-results / wipe-results prompt. Re-import updates the same
  entry (keyed by QuizId, so history/paused stay attached). Nav is now Identity →
  Library → Home(detail) → Take → Results. Core: PausedAttemptService gained
  ClearForQuiz.
- **b13 — Android CI job.** New android-build job (windows-latest, needs
  core-tests): SDK from global.json, JDK 21, `dotnet workload install android
  maui`, Debug build of the player. Gates mobile compiles automatically. GREEN.
- **b14 — Actions bumped to @v5.** Cleared the Node-20 deprecation warning; all
  GitHub Actions now @v5.
- **b15 — Handoff refresh.** Brought this document current (it had been stale at
  b6/b7).
- **b16 — Packaging fix (build.bat).** The package step now zips ONLY the current
  build's version-stamped exe, not `publish\*`. Fixes two things: a leftover exe
  from a previous build (e.g. one still running, which defeats `rmdir /s /q`) can
  no longer make packaging fail; and the user's `settings.json` (encrypted GitHub
  token) / saved `.qbx` can never end up in a distributable zip.
- **b17 — Nullable-warning fix, caught by the Android CI job.** `AttemptRow` in
  HistoryViewModel left `PassFail` (a non-nullable string) unassigned on the
  no-auto-score branch (all-essay attempt) — a latent NRE, flagged as a compiler
  warning only because `android-build` compiles the player. Now every field is
  assigned on every path. (Textbook example of the CI job earning its keep and of
  the "all-fields-assigned" bug family in §9.)
- **b19 — Spell/grammar review groundwork (Core only).** First slice of the
  desktop spell/grammar-check feature. Added `DocumentTextInventory` (Core,
  `Services/`): a pure, WPF-free static walk that yields every authored
  user-facing text field on a `QuizDocument` as a `TextField` — a
  `(TextFieldKind, Label, SectionId?, QuestionId?, Func<string> Get, Action<string> Set)`
  record. Get/Set close over the live model so an accepted correction
  round-trips to the exact source (scalar property, optional property, or a
  `List<string>` element). Grouping ids let the review panel group findings by
  section (the primary UX ask) and jump to the owning question. Deterministic
  reading order. `QuestionHint` is emitted even when empty so an author-written
  hint is checked; callers filter on `.Text`. Design was ported to
  `tools/port/text_inventory_port.py` and run exhaustively first (coverage,
  no-machinery-leak, round-trip), then the C# was written; both are pinned by
  `DocumentTextInventoryTests` (9 facts). **Invariants held:** Core stays at 2
  package refs, stays WPF-free, tests reference only Core; no `.qbx`/format
  change (an ignore-list and any AI settings are desktop-local, like the APK
  link); the Android player is untouched by construction.
  **NOT yet built (next):** the App-side provider layer — `ITextReviewProvider`
  with an `OfflineSpellProvider` (WeCantSpell.Hunspell, pure-managed, one package
  on App only) and the custom-dictionary/ignore-list persisted via
  `SettingsService`/`AppSettings.Extra`; then the by-section review UI on the
  QuizBuilder tab; then the opt-in tier-3 AI grammar pass (provider-selectable
  in settings — `Off`/`Claude`/custom-OpenAI-compatible-endpoint — default off,
  section-scoped, suggestions advisory-only, key stored via the encrypted-token
  machinery, never plaintext). Accepted corrections must route through
  `IQuizDocumentService` (undo/autosave), NOT `TextField.Set` directly.
- **b20 — Offline spell-check engine + provider layer (the "B" increment).**
  Built the engine and its offline provider; the provider-layer item above is
  now DONE except the UI. Split per the agreed (b) design — testable logic in
  Core, the unverifiable engine in App:
  - **Core (tested):** `ISpellDictionary` (IsKnown/Suggest — the seam that keeps
    the pipeline testable without Hunspell), `ITextReviewProvider` (DisplayName +
    `Review(fields)`; one-shot, button-triggered, not live), and
    `SpellReviewEngine` — tokenization with spans, exclusions ({{n}} tokens,
    numbers, alphanumerics like "mp3", URLs, emails, short ALL-CAPS acronyms,
    single letters), ignore-list suppression (trim + lower-invariant, same
    normalization as `TakerKey`), and de-dup into one `TextIssue` per word
    carrying every `TextOccurrence`. Pinned by `SpellReviewEngineTests`.
  - **App (maintainer must confirm at runtime):** `HunspellDictionary` wrapping
    WeCantSpell.Hunspell (API verified against upstream source:
    `WordList.CreateFromStreams`/`Check`/`Suggest`), loading an **embedded**
    en_US SCOWL dictionary (`Resources/Dictionaries/en_US.dic/.aff`, sourced
    from the npm `dictionary-en` package, **MIT/BSD** — clean to bundle;
    `en_US.LICENSE.txt` kept alongside for attribution). `SpellIgnoreListStore`
    persists the custom dictionary in `AppSettings.Extra` under
    `spellcheck.ignoreWords` (JSON array; no `.qbx`/format change).
    `OfflineSpellProvider` composes engine + dictionary + ignore-list. All three
    registered in `App.xaml.cs` DI.
  - **Package count:** App gains ONE ref (WeCantSpell.Hunspell); **Core stays at
    2**. Logic was ported to `tools/port/spell_review_port.py` and run first — it
    caught a real tokenization bug ("mp3" leaving a stray "mp" token) before any
    C# was written.
  - **NOT done (next):** the review UI — a "Check spelling" button on the
    QuizBuilder tab opening a by-section results panel (Replace / Ignore-once /
    Add-to-dictionary), with Replace routing through `IQuizDocumentService` so
    corrections join undo/autosave. Then the opt-in AI grammar provider.
  - **Verification gap to close on your machine:** confirm the embedded
    dictionary loads under the single-file publish (`build.bat`), and that
    Hunspell actually flags a planted misspelling and suggests a fix. The engine
    logic is proved; the engine *dependency* is not.
- **b21 — App compile fix.** b20's App build broke on a dropped
  `new VersionEntry(...)` constructor in `HelpViewModel` (the b19 changelog entry
  lost its opening line during a `str_replace`), leaving a bare `{ "..." }`
  block — `CS1003`. Caught by `app-build` CI; `core-tests`/`android-build` were
  green throughout, confirming the engine + tests were fine. One-line fix.
  Lesson recorded: `validate.py` does not parse C#, so a brace-balanced but
  malformed initializer passes it — after any changelog/initializer edit,
  re-read the whole entry block (now done as a routine check).
- **b22 — Spell-check UI (the "B" increment's UI).** Wired the engine to a real
  interface:
  - **Entry point:** a "Check spelling" button on the Quiz Builder toolbar
    (before New, after a divider). Opens a modal `SpellCheckWindow` built with a
    fresh `SpellCheckViewModel` each time, so it reviews the document as it
    stands (post-edit / post-undo / post-Open), never a stale snapshot.
  - **Grouping:** issues grouped by section, in document order, with a synthetic
    "Quiz (title, description, study cards)" group first for non-section text.
    Each row shows the word, its field label, the word in context, a suggestion
    picker, and Replace / Ignore.
  - **Replace** routes through a new App `SpellFixApplier` (routing proved in
    `tools/port/spell_fix_apply_port.py`): captures an undo snapshot BEFORE the
    edit, then dispatches by `TextFieldKind` — quiz title/description/section
    title via the dedicated service setters; question-internal fields via raw
    `TextField.Set` + `NotifyQuestionChanged`; study cards via `UpdateStudyCard`.
    Splices by offset so a field with the same misspelling twice fixes only the
    targeted instance. After every fix the review RE-RUNS (undo swaps the whole
    document; stale `TextField` closures must not be reused — the guard/staleness
    family again).
  - **Ignore** adds the word to the custom dictionary (`SpellIgnoreListStore`,
    `settings.json`/`Extra`) and re-runs so all occurrences vanish.
  - **Core change:** `TextField` gained an optional `OwnerId` (Guid?, default
    null) so study-card text can be addressed for `UpdateStudyCard` without the
    review layer re-scanning. Backward-compatible (optional trailing param);
    existing call sites and tests compile unchanged. Pinned by a new
    `DocumentTextInventoryTests` fact. **Core still at 2 package refs.**
  - **Study-card Replace subtlety (RUNTIME-UNCONFIRMED):** `ApplyStudyCard`
    computes both sides and lets `UpdateStudyCard` do the write rather than
    pre-writing via the raw setter — otherwise `UpdateStudyCard`'s no-op guard
    (front/back unchanged → skip) would swallow the notification. Logic proved in
    the port; visual deck refresh after a study-card fix is a maintainer check.
  - **Verified here:** validate.py 12/12 (new window's x:Class + 15
    DynamicResource keys resolve), every XAML binding resolves to a VM member,
    every `Click` handler exists in code-behind, brace-balance clean, all three
    ports green. **NOT verifiable here:** MAUI/WPF compile and the Hunspell
    dictionary actually loading/flagging — the "Check spelling" button is now the
    way to confirm that on Windows.
  - **NOT done (next):** the opt-in AI grammar provider (provider-selectable in
    settings — `Off`/`Claude`/custom-OpenAI-compatible-endpoint — default off,
    section-scoped, suggestions advisory, key via encrypted-token store). Also
    optional: a "Check spelling" entry point on the Study Cards tab itself
    (currently the whole-quiz scan on the Builder tab already covers cards).
- **b23 — XAML compile fix.** `SpellCheckWindow.xaml`'s empty-state TextBlock set
  `Style` twice: once as a `Style="{StaticResource Context}"` attribute and again
  via a `<TextBlock.Style>` element (needed for the HasIssues DataTrigger) — WPF
  forbids both (`MC3024`). Folded into the single element style, which already
  used `BasedOn="{StaticResource Context}"` so the styling is unchanged. Caught
  by `app-build`; `core-tests`/`android-build` green throughout. Added a repo-wide
  pre-flight (attribute-`Style=` plus child-`.Style` on the same element) to the
  session's local checks so this class is caught before push next time — the same
  category of gap as b21 (validate.py doesn't compile XAML/C#).
- **b24 — Warning cleanup (CS8714).** b23 built green but warned: the
  spell-check grouping keyed a `Dictionary<Guid?, …>` on a nullable Guid, using
  `null` for the quiz-level group — `Guid?` violates the `notnull` key
  constraint. Switched to a non-nullable `Guid` key with `Guid.Empty` as the
  quiz-level sentinel (safe: sections always get `Guid.NewGuid()`, so no
  collision). Build is now warning-clean. Same nullable-warning family as b17.
  **b23 milestone:** first fully green spell-check build — `build.bat` succeeded,
  634/634 tests, single-file exe published with the embedded Hunspell dictionary.
- **b25 — Study Cards spell-check button + HTML-description fix.**
  - **Study Cards button:** added a "Check spelling" button to the Study Cards
    tab header (beside "+ Add card"). It opens the same whole-quiz
    `SpellCheckWindow` as the Builder tab — study-card text is already in that
    scan (quiz-level group), so this is a convenience entry point, not a
    cards-only checker. Same DI-injected services (`IQuizDocumentService`,
    `ITextReviewProvider`, `SpellIgnoreListStore`, `SpellFixApplier`).
  - **HTML-in-description fix (the real bug):** the quiz description is the one
    authored field carrying markup (safelist b/strong/i/em/br/ul/li). The engine
    was tokenizing the raw string, so tag NAMES ("strong", "br", "ul", "li") were
    flagged as misspellings. Fix: for `TextFieldKind.QuizDescription` only, the
    engine checks `DescriptionParser.ToPlainText(field.Text)` — the same parser
    the renderer/exporters use, so what's checked is exactly what a reader sees.
    Only the description is HTML-bearing (confirmed: all four `DescriptionParser`
    call sites parse the description; nothing parses prompts/choices), so every
    other field is unchanged and a literal `<` there is still checked as typed.
  - **Non-replaceable description issues:** offsets from stripped text don't map
    back to the raw markup, so a splice-Replace could corrupt formatting. Rather
    than build a fragile offset-mapper, description occurrences are flagged
    `Replaceable = false` (new bool on `TextOccurrence`, default true) — they're
    surfaced with context and can be Ignored/added-to-dictionary, but Replace is
    disabled (`SpellIssueRowViewModel.CanReplace = HasSuggestions && Replaceable`;
    the button binds to `CanReplace`). Full description Replace is a possible
    future add via offset-mapping; deliberately deferred as higher-risk, low-value
    (description is a short field).
  - Design proved in `tools/port/description_plaintext_port.py` first (tag names
    don't leak, literal `<` survives, attributed tags stay literal per the
    parser's no-attributes rule, words don't fuse across `<li>`). New
    `SpellReviewEngineTests` facts pin: tag names not flagged, real description
    misspelling flagged-but-non-replaceable, non-description issues replaceable.
  - **Verified here:** validate 12/12, MC3024 pre-flight clean, all four ports
    green, StudyCards Click handler + `CanReplace` binding resolve. **Core still
    at 2 package refs.** Not verifiable here: WPF/MAUI compile, runtime behaviour.
- **b26 — Spelling dictionary management (the "make Ignore powerful" work).**
  Runtime confirmed the checker flags correct domain terms a general dictionary
  doesn't know (licensure×7, subagent), with bad suggestions ("censurer"). The
  engine is right; the gap was no easy way to teach it vocabulary. Fix, App-only:
  - **"Ignore" → "Add to dictionary".** The button already added the word to the
    custom dictionary and re-ran the review (so all occurrences vanished in one
    click — it was already "Ignore All"). Relabelled to say what it does; the
    Replace/Ignore semantics are unchanged.
  - **Settings "Spelling dictionary" card.** New section on the Settings tab
    listing every custom word (sorted), with a text box + "Add word" to add a
    term by hand and a "Remove" per word. Backed by the existing
    `SpellIgnoreListStore` (already had Add/Remove/GetWords), surfaced via new
    `SettingsViewModel` members (`SpellWords`, `NewSpellWord`,
    `AddSpellWordCommand`, `SpellWordRow` with a remove command). The list
    refreshes when the Settings tab is shown (`IsVisibleChanged`), so words added
    via the dialog appear without a restart. `SettingsViewModel` gained a
    `SpellIgnoreListStore` ctor param — DI supplies it (both are singletons;
    `SettingsViewModel` is DI-only).
  - No `.qbx`/format change (dictionary is in `settings.json`/`Extra`). Core
    untouched — 634 tests unchanged. Verified: validate 12/12, MC3024 clean,
    balance clean, all new bindings resolve, DI wiring confirmed.
- **b27 — AI grammar review, phase 1: settings + secure key (no network).**
  First of three phases for the opt-in AI pass. This phase adds only
  configuration and secret storage — nothing calls the network yet.
  - **Core model:** `AiProvider` enum (`Off` default / `LocalEndpoint` /
    `Claude`) and `AiReviewSettings` (provider, `LocalEndpointUrl`, `Model`) as a
    typed field on `AppSettings`. Off by default, so upgrading adds nothing that
    reaches the network. Serialises as a string (existing `JsonStringEnumConverter`).
  - **Key storage (option C):** `AiKeyProtector` — a minimal, isolated DPAPI
    protector (CurrentUser, machine-bound) with its OWN entropy, wrapping the
    existing `ProtectedDataShim`. Deliberately NOT reusing/refactoring the
    stateful, passphrase-capable `TokenProtector` (leaves that tested,
    slightly-flaky code alone). Key ciphertext lives in `Extra` under
    `ai.reviewKey`; `SettingsService` gained `SetAiReviewKey`/`GetAiReviewKey`/
    `HasAiReviewKey`. Machine-bound is correct for an API key (re-enter if the
    settings file is copied).
  - **Settings UI:** provider dropdown (privacy-first order: Off, Local, Claude),
    conditional endpoint/model fields for Local, a cloud-notice banner for Claude
    stating plainly that content is sent to Anthropic only when a check is run,
    and an encrypted API-key `PasswordBox`. The key follows the GitHub-token
    discipline exactly: read from the password box at the point of use, passed
    straight to the VM, never bound to a property or held in a field, box cleared
    after save.
  - **Tests:** `AiKeyProtectorTests` + `SettingsServiceAiKeyTests` — round-trip,
    blank/null, wrong-scheme, corrupted-base64, unicode, persist-across-reload,
    key-stored-protected-not-plaintext, default-Off. BOTH join
    `[Collection(ProtectedDataShimCollection.Name)]` — mandatory, since they swap
    the global shim delegates (the documented DPAPI-flake race).
  - **Verified here:** validate 12/12, MC3024 clean, balance clean, all 10 AI
    Settings bindings resolve, `OnSaveAiKeyClick` handler present, no other
    `ISettingsService` implementer to break. **Core package count unchanged.**
    Not verifiable here: WPF compile, DPAPI on real Windows, runtime.
- **b28 — xUnit test-build fix.** b27's new test code used `Assert.NotContains`
  (does not exist — it's `Assert.DoesNotContain(substring, actual)`) and a
  `.Where()` before `Assert.Single` (xUnit2031 wants the predicate overload; a
  latent one in `SpellReviewEngineTests` surfaced too). Both fixed; no product
  code changed. `core-tests` builds the test project with xUnit analyzers as
  errors, which validate.py doesn't run — added greps for both patterns to the
  local pre-flight. (Third CI-caught compile-class error in this arc: b21 C#,
  b23 XAML, b28 test-API — all from the same root, that the environment here
  can't run the compiler/analyzers.)
- **b29 — AI grammar review, phase 2: engine + local-endpoint provider (no UI).**
  The machinery that turns quiz text into a grammar check and the reply into
  concrete, anchored suggestions. Local-first so the whole pipeline works with no
  cloud account or cost.
  - **Core contracts:** `IGrammarReviewProvider` (async `ReviewAsync`),
    `GrammarSuggestion` (field id + span + original + rewrite + explanation),
    `GrammarReviewResult` (Ok/Failed, GitHubResult-style), `GrammarField` (id +
    label + HTML-stripped text). Deliberately SEPARATE from the spelling
    `TextIssue`/`ITextReviewProvider` — grammar is async, phrase-level, and
    carries an explanation, so overloading the working (synchronous) spell
    interface was rejected.
  - **Core engine (tested):** `GrammarReviewEngine` — system instruction
    (JSON-only, no style rewrites, verbatim "original"), `BuildUserPrompt`
    (numbered non-empty fields), and `ParseResponse` — the risk-bearing parser.
    It survives: bare array, ```json``` fences, prose-wrapped JSON, object
    wrappers ({suggestions:[…]}), malformed JSON (→ clean Failed), empty array
    (→ Ok with none, NOT an error), string field ids, and — critically — DROPS
    any suggestion whose "original" can't be located in its field (hallucinated
    span) or references an unknown field or is a no-op. Anchors each survivor to
    the real source span (exact, then whitespace-tolerant), so an accepted
    rewrite (phase 3) splices at a true offset. Proved in
    `tools/port/grammar_prompt_parse_port.py` (13 cases) first; pinned by
    `GrammarReviewEngineTests`.
  - **App provider:** `LocalEndpointReviewProvider` — async POST to an
    OpenAI-compatible `/chat/completions` (Ollama/LM Studio/…), mirrors
    `GitHubService`'s injectable-HttpClient pattern. Appends the chat path if the
    base URL omits it; pulls `choices[0].message.content`; hands it to the
    engine. Every expected failure (no endpoint, unreachable, non-200, malformed
    envelope, cancellation) → `GrammarReviewResult.Failed` with plain words, never
    an exception to the caller. `HttpClient` is BCL — App package count unchanged.
  - **DI:** registered as `IGrammarReviewProvider`, reading endpoint/model from
    settings at call time via a closure (settings change takes effect without
    rebuild). Nothing invokes it yet — startup unaffected.
  - **NOT done (phase 3):** the scope picker (section / study-cards / whole-quiz),
    the "AI grammar check" entry point, and the accept/reject diff panel
    (one-by-one + accept-all, all through undo). Then the Claude provider.
  - **Verified here:** validate 12/12, xUnit anti-pattern pre-flight clean, all
    five ports green, balance clean, DI usings/wiring confirmed. **Core still at 2
    package refs.** Not verifiable here: compile, and the real network call to a
    local model (the maintainer's Ollama check once phase 3 gives it a button).
- **b30 — AI grammar review, phase 3: the runnable UI.** The feature is now
  usable end to end (local endpoint).
  - **Entry points:** an "AI grammar check" button next to "Check spelling" on
    BOTH the Quiz Builder and Study Cards toolbars (separate from spelling — the
    two are different tools: instant/offline/dictionary vs async/network/diffs).
  - **`GrammarCheckWindow` + `GrammarCheckViewModel`:** a scope dropdown
    (section / study cards / whole quiz — the Section option only appears when
    launched with a section context; Builder defaults to whole-quiz, Study Cards
    tab defaults to study-cards), a Run button, async cancellable run with a busy
    state, plain-words error display (the provider already returns
    `GrammarReviewResult.Failed`), and suggestion rows shown as a before→after
    diff (strikethrough original → green rewrite) with the reason. Accept /
    Reject per row + Accept all. When the provider is Off, Run short-circuits
    with a "turn it on in Settings" message.
  - **Accept routing:** reuses `SpellFixApplier.Apply` (span + replacement →
    undo), so every accept — including Accept-all — is Ctrl+Z-reversible. The
    applier's offset guard skips a suggestion whose span shifted from an earlier
    accept in the same field; a re-run realigns.
  - **Async pattern:** `RunAsync` is a public VM method awaited from the
    code-behind Run click (the house pattern — mirrors GitHub connect — not an
    `async void` RelayCommand).
  - **Core bridge:** `GrammarScopeBuilder` turns the inventory + scope into the
    engine's `GrammarField`s, strips the description via
    `DescriptionParser.ToPlainText` (tags never reach the model), drops empties,
    assigns stable ids, keeps an id→`TextField` back-map for routing accepts, and
    marks the description non-replaceable (offsets on stripped text — Accept
    disabled, with an inline note to edit it directly). Proved in
    `tools/port/grammar_scope_port.py`; pinned by `GrammarScopeBuilderTests`.
  - **DI:** both views gained `ISettingsService` + `IGrammarReviewProvider` ctor
    params (DI supplies them — both registered). New second
    `BoolToVisibilityConverter` instance with `Invert="True"` for the
    can't-auto-apply note.
  - **Verified here:** validate 12/12 (new window x:Class + 15 keys resolve),
    MC3024 clean, xUnit anti-patterns clean, all 15 window bindings resolve, all
    5 window Click handlers present, both AI buttons+handlers present, all 6
    ports green, model API in the new test confirmed (concrete Question
    subclasses). **Core still at 2 package refs.** Not verifiable here: WPF
    compile, and the real Ollama round-trip (maintainer runtime check).
  - **NOT done (last piece):** the Claude provider — a thin
    `IGrammarReviewProvider` variant reusing `GrammarReviewEngine`, with
    Anthropic Messages auth (`x-api-key`, `anthropic-version`) and the key from
    `GetAiReviewKey()`. Selected when `AiProvider.Claude`.
- **b31 — AI grammar review: Claude provider (completes the arc).** The cloud
  transport, the last planned piece.
  - **`ClaudeReviewProvider`:** async POST to `https://api.anthropic.com/v1/messages`,
    Messages-API shape (verified against current Anthropic docs via web search):
    headers `x-api-key` + `anthropic-version: 2023-06-01`; body has a TOP-LEVEL
    `system` field (not a system message) plus the user turn, `max_tokens` and
    `temperature: 0`; reply text pulled from the first `text` block in `content`
    (`content[0].text`, not OpenAI's `choices[0].message.content`). Reuses the
    Core `GrammarReviewEngine` for prompt + parse. Key from the DPAPI-protected
    `GetAiReviewKey()`, read at call time, never held. Per-status error messages
    (401 bad key, 403 model, 429 rate limit, 5xx server), plus unreachable/
    cancelled/malformed → `GrammarReviewResult.Failed`, never an exception.
  - **`DispatchingGrammarProvider`:** the single `IGrammarReviewProvider` the app
    depends on. Reads the active `AiProvider` from settings per call and forwards
    to local or Claude (or fails clearly when Off). Keeps the view models unaware
    of provider selection; switching in Settings takes effect on the next check,
    no rebuild. DI now builds both concrete providers (each with its settings
    closure) and wraps them in the dispatcher.
  - App-only; Core untouched (671 tests). **Verified here:** validate 12/12,
    xUnit + MC3024 clean, a proper state-machine brace/paren scan confirms
    balance (the crude regex stripper false-positived on the interpolated
    `$"...({status})..."` error strings — the state-machine check is the better
    tool and is now the one to trust), all 6 ports green, `GetAiReviewKey()` call
    + Messages shape confirmed. **Least-verifiable piece of the whole arc:** the
    live Claude request/response — matched from docs, but a real key + call on
    the maintainer's machine is the confirmation. Same for the local endpoint vs
    a real Ollama.
  - **Arc complete (b19–b31):** offline spell-check (inventory, engine, UI,
    dictionary management, HTML-strip) + opt-in AI grammar review (settings +
    DPAPI key, engine + resilient parser, scope/accept-reject UI, local + Claude
    providers). Next natural runtime step is purely the maintainer's: exercise
    both providers live.
- **b32 — new question types: Numeric + Dropdown (Core + desktop; mobile +
  exporters deferred).** Chosen first among the audit's feature ideas because new
  types change the `.qbx` format, and the format should settle before iOS work.
  - **Core (correctness-complete):** `NumericQuestion` (Target, Tolerance, Unit;
    grades within-tolerance-inclusive, negative tolerance clamped to exact,
    inf/nan rejected, invariant-culture parse — proved in
    `tools/port/numeric_grading_port.py`, pinned by `NumericDropdownGradingTests`)
    and `DropdownQuestion` (reuses the `Choice` list + `ChoiceIndex`; grader
    delegates to the same single-choice logic, with a test asserting the
    equivalence so they can't diverge). New `[JsonDerivedType]` discriminators
    "numeric"/"dropdown"; `QuestionKind` appended (not inserted). `.qbx`
    `CurrentFormatVersion => 3`; `PackageBackwardCompatTests` still green (reads
    old files). Also updated: `AnswerDescriber`, `DocumentTextInventory`
    (dropdown choices are spell-checkable), `QuizCompiler.ShuffleAnswers`
    (dropdown shuffles like single-choice so authored order doesn't leak the
    answer; numeric no-op).
  - **Desktop UI:** type picker + `CreateQuestion` factory + editor-factory `For`
    entries; `NumericEditorViewModel` (target/tolerance/unit) and
    `DropdownEditorViewModel` (reuses `ChoiceListEditorViewModel`, single-correct)
    + their DataTemplates; take rendering via new `IsNumeric`/`IsDropdown` flags,
    a `NumericTemplate` (text box bound to the shared `TextAnswer` + unit label)
    and `DropdownTemplate` (ComboBox over `Choices`, `SelectedChoice` routes
    through the same `IsSelected`→`ChoiceIndex` path); preview `AnswerText` cases.
  - **DEFERRED (agreed): exporters + mobile.** The four exporters
    (Word/Excel/HTML/web) switch on type with NO default-throw, so a
    numeric/dropdown question currently exports its prompt but not its answer body
    — safe degradation, not a crash. The Android player's take UI doesn't render
    the two types yet. A `.qbx` using them opens and grades correctly on both
    desktop and mobile; only these two presentation surfaces lag. Two follow-on
    builds planned: exporters, then mobile.
  - **Verified here:** validate 12/12, MC3024 clean, xUnit anti-patterns clean,
    state-machine balance clean on all 11 changed files, editor `vm:` namespace
    matches, all take bindings + both take templates + both editor templates
    resolve, numeric port + full port regression green. **Core still at 2 package
    refs.** Not verifiable here: WPF compile, runtime.

### Tier-1 mobile backlog: COMPLETE. Quiz library: COMPLETE.
Study Cards, history, pause/resume (the decided tier-1 set) all shipped, plus the
library (the biggest post-tier-1 feature). The old §13 "not yet built" wording is
historical.

### On timed quizzes (still deferred — "option B")
The player does NOT enforce a time limit, and that is correct: the .qbx /
QuizDocument has NO time-limit field. TimeLimitMinutes lives only on QuizSettings
(a desktop-local setting) and is never serialized into the .qbx. Making timed
quizzes portable = add optional TimeLimitMinutes to QuizDocument (author into the
.qbx, desktop writes it, player reads+enforces; desktop TakeQuizViewModel has the
full timer/auto-submit reference). Product owner deferred this. Same story for the
APK link and GitHub-tab info: desktop-local settings, not .qbx content.

### Suggested next steps (none started)
- Library search/sort (natural once there are many quizzes).
- One-time migration adopting pre-existing sandbox files into the library.
- Timed quizzes ("option B" above) — the notable format-level gap.
- App icon/monogram (still placeholder); iOS target (needs a Mac).
- To publish the APK: `build-android.bat release` (needs QB_KEYSTORE* env vars) →
  GitHub Releases → upload the .apk → copy the asset URL → paste into the GitHub
  tab. The APK lives under QuizBuilder.Player/bin/Release/net10.0-android/ (not in
  the repo; bin/ is gitignored).

### Where the project is right now (v0.26.0)
- **Two apps now share one Core.** The original **WPF desktop app** (`net8.0`)
  and a new **.NET MAUI Android player** (`net10.0-android`) both reference
  `QuizBuilder.Core`, which is now **multi-targeted `net8.0;net10.0`**. Scoring,
  the `.qbx` format, and the domain model are shared by construction — the mobile
  player never re-implements grading.
- **The Android player works end to end on a device.** Built, deployed to an
  Android emulator, and run: identity capture (first/last name + email) → `.qbx`
  import → take (all **8** question types, touch-first) → grade via Core →
  results → **email results via the native mail composer**. The score matches the
  desktop app because it is the *same Core grader*.
- **Desktop app is unchanged and still green.** `dotnet build` on the solution
  builds `QuizBuilder.Core` (both `net8.0` and `net10.0` slices),
  `QuizBuilder.Tests` (`net8.0`), and `QuizBuilder.App` (`net8.0-windows`). The
  MAUI project is in the `.sln` but has **no `Build.0`**, so a plain solution
  build skips it (it needs the MAUI workload, which desktop/CI runners lack).
- **CI is green on all three jobs** (`.github/workflows/build.yml`): `core-tests`
  (ubuntu, full xUnit suite, **612/612** — the old DPAPI flake was fixed in b3),
  `app-build` (windows, publishes the self-contained WPF exe), and `android-build`
  (windows, compiles the MAUI player — added in b13). All actions on `@v5`.
- **Repo:** `severdthumbz-coder/QuizBuilder`, branch `main`, working tree clean
  and pushed as of this handoff. The push-first workflow (add/commit/push → wait
  for the green checkmark → build locally) remains the gate.

### What this session did (v0.25 → v0.26)
Built the entire MAUI Android player from nothing, got it compiling green, and
ran it on a device. New project `QuizBuilder.Player` (`net10.0-android`, MAUI 10)
with: touch-first pages (identity → home/import → take → results); eight
per-type answer widgets behind a `DataTemplateSelector`; `.qbx` import via file
picker + Android VIEW/SEND intents; a native-mail results composer; and a
`build-android.ps1`/`.bat` pair that auto-detects the whole Android toolchain.
Design follows the UI/UX Pro Max rules (semantic light/dark tokens, 48dp touch
targets, one CTA per screen, inline validate-on-blur). See §13 for the full
build story, the toolchain lessons, every fix applied, and the next-session plan.

### The .NET 10 / MAUI build — how the Android app is built
- **The MAUI player targets `net10.0-android`.** MAUI 10 ships in lockstep with
  .NET 10, which is why Core gained a `net10.0` target. The player consumes
  Core's `net10.0` slice; the desktop app consumes Core's `net8.0` slice. One
  source, two hosts.
- **`global.json` is pinned to a stable .NET 10 SDK** (`version: 10.0.100`,
  `rollForward: latestFeature`, `allowPrerelease: false`). This is load-bearing:
  the machine also has a **.NET 11 preview SDK**, and without the pin, roll-
  forward jumps to 11 and `dotnet workload install maui-android` then pulls a
  **mismatched net11 preview workload band** against a `net10.0-android` project.
  The pin keeps everything on the stable net10 band. `dotnet --version` run from
  the repo folder MUST print `10.0.x`, not 11 — that is the canary.
- **Build the Android app with `build-android.bat`** (Debug APK, self-contained,
  installs directly) or `build-android.bat release` (signed APK + AAB when the
  `QB_KEYSTORE*` env vars are set). The `.bat` wraps `build-android.ps1`, which
  is the single source of truth. The script checks the toolchain, sanity-builds
  Core's net10 slice first (fast fail), then builds the app, and reports the APK
  path. **Full command reference and the fast dev-loop (`dotnet build -t:Run`)
  are in §13.**
- **Required toolchain (all detected/handled by the script):** stable .NET 10
  SDK; the **maui-android workload** (`dotnet workload install maui-android` —
  separate from the SDK); the **Android SDK** (not bundled by the workload —
  Android Studio's wizard installs it to `%LOCALAPPDATA%\Android\Sdk`); a **JDK**
  (Android Studio bundles one at `…\Android Studio\jbr`); and the **API-36
  platform** (`android.jar`, auto-installed by the script via
  `InstallAndroidDependencies` on first run).

### Format version (unchanged this arc)
`.qbx` `FormatVersion` is **2** (bumped in v0.25 for the sequence type). A v1
file still opens in v2 (reading ≠ upgrading). The mobile player reads v2 `.qbx`
files through the same `QuizPackageService` the desktop uses.

### Immediate next-step options
Nothing is blocking; the tree is all-green (CI 3/3, on-device confirmed). The CI
test-isolation bug, tier-1 mobile, the quiz library, the Android CI job, and the
Node-20 actions bump are all DONE (see §0). Open candidates, none started:
- **Library search/sort** — natural once there are many quizzes. Small.
- **One-time migration** adopting pre-existing sandbox files into the library.
- **Timed quizzes ("option B", see §0)** — the notable format-level gap; needs a
  `.qbx`/QuizDocument change plus desktop authoring plus a mobile timer.
- **Desktop feature work from §14** (note the drag-and-drop *sequence* type
  already shipped in 0.25.0, so §14's #1 is partly done — hotspot/numeric types
  are the fresh candidates).
- **Polish/housekeeping:** replace the placeholder app icon; test the email
  composer on a real phone (emulators usually have no mail app); iOS target
  (needs a Mac).

---

## 0b. HISTORICAL: the Sequence question arc (v0.25, shipped)

The prior arc added the **Sequence question type** (the 8th type). Kept here for
reference since it is the most recent domain feature.

A taker drags items into the correct order; scoring is **adjacent-pair partial
credit** (each correctly-ordered neighbouring pair earns a share, so one
misplaced item does not fail the whole question). Model: `SequenceQuestion` with
`Items` in correct order (the answer key). Presentation: the shuffle the taker
sees is a projection on the compiled question —
`CompiledQuestion.SequencePresentation` (a permutation of item indices); the
model's `Items` are never reordered (mirrors `MatchingOptions`). Guard: never
the identity permutation for n≥2. Wired end-to-end across all App integration
points, every exporter, Excel import, and **pause/resume persistence**
(`SequencePresentation` is saved in the paused snapshot, or a resumed sequence
would show the answer). An untouched sequence counts as unanswered → scores 0.

Test suites from that arc (all in CI): `SequenceQuestionTests`,
`SequencePresentationTests`, `PackageBackwardCompatTests` (a v1 `.qbx` still
opens), and `MobileReadPathContractTests` (pins the Core slice the mobile player
depends on — this is the suite involved in the current CI note; see §13).

---

## 1. What this is

Originally a portable Windows desktop **Quiz Builder** (WPF / .NET 8 / C# /
MVVM); **as of v0.26 also a .NET MAUI Android player** that shares the same
`QuizBuilder.Core`. An author builds quizzes, takes them, and exports them on
desktop; a taker imports a `.qbx` and takes quizzes on Android. Everything is
local — no cloud, no account, no LMS, on either platform.

**Portability is a hard requirement.** On desktop, settings and stored data are
written *beside the .exe* (never AppData, never the registry); the app publishes
as a single self-contained file. On mobile, the same Core services write into
the **app sandbox** (`FileSystem.AppDataDirectory`) via their `overrideDirectory`
constructor seam — the desktop's "beside the exe" rule has no meaning on a phone.

### How to build and run it

**Desktop (WPF):**
```
build.bat                 clean, build, test, publish, package
build.bat --no-test       skip tests
build.bat --no-publish    build + test only
build.bat --quiet         don't prompt to launch at the end
```
Requires a **.NET 10 SDK** (the repo's `global.json` now pins `10.0.100`; a
.NET 8 SDK also satisfies the desktop's `net8.0` targets, but the MAUI player
REQUIRES .NET 10, so a net10 SDK is the one to have installed). The script
checks the SDK up front and gives a clear message instead of NETSDK1045.
Output: `publish\QuizBuilder vX.Y.Z.B.exe` — self-contained, single file.

**Android (MAUI):**
```
build-android.bat                 Debug APK (self-contained, installs directly)
build-android.bat release         Release APK + AAB (needs QB_KEYSTORE* env vars)
build-android.bat install         Debug APK, then adb-install to a connected device
build-android.bat clean           clean first
```
Requires the **.NET 10 SDK**, the **maui-android workload**, the **Android SDK**,
a **JDK**, and the **API-36 platform** — the script detects/installs all of these
and prints what it found. See §0 above for the toolchain summary and §13 for the
exact fast dev-loop command, the emulator setup, and every gotcha.

**GitHub / CI is the primary gate.** Workflow: `git add/commit/push` to `main` →
GitHub Actions runs `build.yml` (all three jobs must go green) → then build locally.
Check with `gh run list` / `gh run watch` / `gh run view <id> --log-failed`.

---

## 2. THE CRITICAL CONSTRAINT (read this too, before touching code)

**The AI assistant cannot compile or run this app.**

- No .NET SDK in the environment.
- WPF cannot run on Linux.
- NuGet is not allowlisted.

**The workflow that has worked for ~26 rounds:**

1. AI writes C#.
2. AI verifies logic by **porting the tricky parts to Python or JS and actually
   running them** before writing the C#.
3. AI runs `tools/validate.py` (12 static checks) and a set of hand-rolled greps.
4. AI zips to `/mnt/user-data/outputs/QuizBuilder.zip`.
5. **The user builds on Windows** (`build.bat`) and pastes the build log back.
6. AI fixes whatever the real compiler found.

Do not promise a build is green. Only the user's Windows build proves that.

---

## 3. Solution structure

```
QuizBuilder.sln
├── QuizBuilder.Core/     net8.0;net10.0   ← portable, WPF-free, MULTI-TARGETED
├── QuizBuilder.App/      net8.0-windows    ← WPF desktop host (uses Core net8)
├── QuizBuilder.Player/   net10.0-android   ← MAUI Android player (uses Core net10) [NEW v0.26]
├── QuizBuilder.Tests/    net8.0            xUnit, 612 test methods
├── build.bat             desktop: 5-stage build, REFUSES to publish if tests fail
├── build-android.ps1     MAUI: toolchain-detecting Android build (SDK/JDK/platform) [NEW]
├── build-android.bat     thin wrapper over build-android.ps1 [NEW]
├── version.json          single source of version truth (now 0.26.0)
├── global.json           pins SDK to STABLE .NET 10 (10.0.100) — see §0 [CHANGED]
├── Directory.Build.props
├── tools/validate.py     12 static checks; XML check now covers .xml/.manifest [CHANGED]
├── assets/               icon.svg / icon.ico / make-icon.py
└── .github/workflows/build.yml   (3 jobs: core-tests, app-build, android-build)
```

**The `.sln` lists `QuizBuilder.Player` with `ActiveCfg` but NO `Build.0`.** This
is deliberate: a plain `dotnet build QuizBuilder.sln` (desktop, CI) skips the
Android project, which needs the MAUI workload the desktop/CI runners lack. The
IDE can still build the player on demand; `build-android.bat` builds it directly.

### Package references — HELD DELIBERATELY LOW

| Project | TFM | Packages |
|---|---|---|
| Core | `net8.0;net10.0` | **exactly 2, per-TFM-conditional**: `System.Security.Cryptography.ProtectedData` (8.0.0 / 10.0.0), `Microsoft.Extensions.DependencyInjection.Abstractions` (8.0.2 / 10.0.0) |
| App | `net8.0-windows` | `Microsoft.Extensions.DependencyInjection` |
| Player | `net10.0-android` | `Microsoft.Maui.Controls`, `CommunityToolkit.Mvvm`, `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Logging.Debug` |
| Tests | `net8.0` | xUnit 2.9.2, Test.Sdk 17.11.1, runner.visualstudio 2.8.2, coverlet |

**Core is still at 2 package refs and must stay there.** The multi-target made
them TFM-conditional (net8 majors for net8, net10 majors for net10) so neither
build resolves a mismatched-major assembly. No PDF/Word/Excel/image/git library.
Instead: PDF = browser print; .docx/.xlsx = written by hand via
`System.IO.Compression`; GitHub = REST over `HttpClient`; image dimensions =
parsed by hand. **The Player's MAUI packages do NOT count against Core's limit —
Core stays clean; the MAUI dependencies live only in the Player project.**

### The MAUI player (`QuizBuilder.Player`) at a glance
```
QuizBuilder.Player/
├── App.xaml(.cs)              merges Colors/Styles dicts; registers 3 converters
├── AppShell.xaml(.cs)         single-stack flow; routes: home/take/results
├── MauiProgram.cs             DI: session singleton, importer, email svc, VMs, pages
├── Models/                    TakerIdentity, TakeSession
├── Services/
│   ├── QuizSessionService     THE SPINE: holds identity + loaded quiz + take state;
│   │                          constructs QuizPackageService/QuizCompiler/QuizGrader
│   │                          DIRECTLY (no DI graph, no DPAPI) — the exact sequence
│   │                          pinned by MobileReadPathContractTests
│   ├── QbxImporter            copies .qbx into FileSystem.AppDataDirectory, loads via Core
│   ├── IncomingFileHandler    static bridge for Android VIEW/SEND "open with" intents
│   ├── PlatformUri(.Android)  partial: content:// URI → stream via ContentResolver
│   ├── ResultsEmailService    native mail composer, pre-filled results report
│   ├── InputValidation        email/name validators (GeneratedRegex)
│   ├── BytesToImageSourceConverter   the MAUI per-host image converter (Core stays imaging-free)
│   └── CommonConverters       NotEmpty, InverseBool
├── ViewModels/
│   ├── IdentityViewModel      name+email, inline validate-on-blur
│   ├── HomeViewModel          import + start (Start command UNGATED — see §10)
│   ├── TakeViewModel          one-question-at-a-time nav + submit
│   ├── ResultsViewModel       score + email + restart
│   └── QuestionPresenters.cs  8 per-type presenter classes + SelfList host trick
├── Views/                     Identity/Home/Take/Results pages + QuestionTemplateSelector
├── Platforms/Android/         MainActivity (intent filters), MainApplication, manifest
└── Resources/                 Colors.xaml, Styles.xaml, OpenSans font, icon/splash SVGs
```

---

## 4. ARCHITECTURAL INVARIANTS (do not break these)

These have been re-verified in every audit. Breaking one is a regression.

1. **Core has exactly 2 package references.**
2. **Core is WPF-free.** No `System.Windows`, no `BitmapImage`, no
   `System.Drawing`. This is what makes a MAUI companion app possible (§13).
3. **Tests reference ONLY Core — never App.** All testable logic must therefore
   live in Core.
4. **TFMs:** Core `net8.0` (portable), App `net8.0-windows`, Tests `net8.0`.
5. **Exporters take resolver delegates (`Func<...>`), not services.** They are
   pure functions of their inputs.
6. **Enums persist BY NAME** (`JsonStringEnumConverter`). Store `int` seconds,
   not `TimeSpan`.
7. **`SettingsService.JsonOptions` is the one shared serializer** (camelCase +
   string enums). The polymorphic `Question` (`$kind` discriminator) rides on it
   automatically. Used by .qbx, history, paused attempts, and question bank.
8. **ViewModels never touch WPF imaging types.** `BytesToImageConverter` does
   bytes→`BitmapImage` in the View layer.
9. `System.Text` is **NOT** in Core's ImplicitUsings — add
   `using System.Text;` explicitly when needed.

---

## 5. Domain reference (what the app actually models)

### The 8 question types
All derive from `Question` (abstract, polymorphic `$kind` JSON, `Clone()` mints a
fresh Id via `CopyBaseTo`):

| Class | Notes |
|---|---|
| `MultipleChoiceSingleQuestion` | `Choices` (Text/IsCorrect), one correct |
| `MultipleChoiceMultipleQuestion` | `Choices`, several correct |
| `TrueFalseQuestion` | `CorrectAnswer` bool |
| `ShortAnswerQuestion` | text match |
| `FillInTheBlankQuestion` | blanks kept in sync by `BlankSynchroniser` |
| `MatchingQuestion` | `Pairs` (Left/Right); right column shuffles at compile |
| `SequenceQuestion` | `Items` in correct order; presentation shuffles at compile via `CompiledQuestion.SequencePresentation`; adjacent-pair partial credit. Added 0.25.0 |
| `EssayQuestion` | `RubricNotes`; manual review, not auto-scored |

Base members: `Id`, `Prompt`, `Points`, `Hint`, `ImageRelativePath?`,
`KindDisplayName`.

### The 12 tabs (`NavDestination`)
`QuizBuilder`, `Settings`, `Theme`, `Preview`, `Take`, `StudyCards`,
`FlashCards`, `QuestionBank`, `Publish`, `GitHub`, `Help`

### The 5 built-in themes
Academic, Modern Minimal, Dark Exam, Playful, Corporate
(defined in `Theming/BuiltInThemes.cs`; contrast is unit-tested)

### Core service index (27 services in `QuizBuilder.Core/Services/`)

**Document & storage**
- `QuizDocumentService` — the live `QuizDocument`; all mutations (Add/Move/Remove
  question & section) go through it and raise `DocumentChanged`
- `QuizPackageService` — reads/writes `.qbx`; content-hashed image dedup
- `SettingsService` — `settings.json`; owns the shared `JsonOptions`
- `AttemptHistoryService` — `history.json` (completed attempts)
- `PausedAttemptService` — `paused-attempts.json` (in-progress, 50 cap)
- `QuestionBankService` — `question-bank.json` (reusable pool)
- `AutoSaveService` — periodic save timer

**Quiz mechanics**
- `QuizCompiler` — document + settings → `CompiledQuiz` (selection modes,
  section filter, shuffling)
- `QuizGrader` — scores answers → result
- `AttemptRecordBuilder` — flattens a graded attempt for storage (answers become
  text here)
- `AnswerDescriber` — renders the correct answer as text, per question type
- `PausedAttemptPaper` — rebuilds a `CompiledQuiz` + answers from a snapshot
- `FlashDeck` — builds flash cards from quiz questions or study cards
- `BlankSynchroniser` — keeps fill-in-the-blank `Blank` list in step with
  `{{n}}` tokens in the prompt

**Export / import**
- `HtmlExporter` — printable HTML (PDF via browser print)
- `QuizWebExporter` — self-grading standalone HTML (JS grader + timer)
- `WordExporter` — hand-written OOXML `.docx`
- `ExcelExporter` / `ExcelImporter` — `.xlsx` round-trip for bulk editing
- `QuizSheetSchema` — the shared column layout for the two above
- `ImageDimensions` — parses pixel dims from PNG/GIF/JPEG byte headers
- `DescriptionParser` — inline formatting (bold/italic) in descriptions

**Infrastructure**
- `NavigationService` — tab switching
- `ThemeService` — applies `ThemeTokens` as WPF resources
- `GitHubService` — REST over `HttpClient` (verify token, PUT file, Pages)
- `TokenProtector` / `ProtectedDataShim` — DPAPI or passphrase token storage
  (**Windows-only path — see §13 blocker 3**)

### `AppSettings` shape
Top level: `Version`, `Quiz`, `Theme`, `Publish`, `GitHub`, `Shell`, `AutoSave`,
`Extra`.

`QuizSettings` (the one that drives compilation/grading):
- `GradingScope` — `AllSections` | `SelectAtQuizTime`
- `PassMarkBasis` — `QuestionCount` | `TotalPoints`
- `PassPercentage`
- `SelectionMode` — `AllQuestions` | `ExactCountPerSection` | `TotalCount`
- `QuestionCountPerSection` (Dictionary), `TotalQuestionCount`
- `RandomizeQuestionOrder`, `RandomizeAnswerOrder`
- `TimeLimitMinutes` (`int?`, null = untimed)
- `FlashCardSource` — `Quiz` | `StudyCards` | `Both` (first value is the
  default for older settings files — do not reorder)
- `DefaultPoints` (per question kind)
- `ResultsDisplayMode` — `AfterEachQuestion` | `AtEnd`

---

## 6. The .qbx file format (IMPORTANT for the MAUI app)

A `.qbx` is a plain **ZIP** containing:

```
manifest.json     { FormatVersion: 1, ... }
quiz.json         the QuizDocument (polymorphic questions via $kind)
images/           content-hashed image files (dedup by hash)
```

- `CurrentFormatVersion = 1`.
- Reading a file with a **higher** FormatVersion throws a clear
  "please update" error rather than crashing — forward-compat is already handled.
- Written/read by `QuizPackageService` (async, stream-based).
- No proprietary encoding. Any platform that can unzip + parse JSON can read it.

---

## 7. Feature inventory (all shipped and building)

| Feature | Version | Notes |
|---|---|---|
| Core spine, 8 question types, MVVM shell, themes | 0.1–0.15 | |
| Export PDF / Word / Excel / HTML, xlsx import | 0.1–0.15 | hand-written OOXML |
| GitHub PAT + Pages publish | 0.1–0.15 | REST over HttpClient |
| Images in questions + study cards | ≤0.15 | content-hashed in package |
| Self-grading web export | ≤0.15 | single HTML file, grades offline |
| **#4 Web quiz timer** | 0.16.0 | countdown auto-submits, mirrors app |
| **#1 Choose sections at quiz time** | 0.17.0 | `GradingScope.SelectAtQuizTime` |
| **#2 Question selection modes** | 0.18.0 | AllQuestions / ExactCountPerSection / **TotalCount** (proportional) |
| **#3 Save & continue later** | 0.19.0 | paused-attempt snapshots |
| Removed dead `INavigationAware` | 0.19.1 | cleanup |
| **Question bank** | 0.20.0 | reusable pool, `question-bank.json` |
| **Drag-to-reorder sections** | 0.20.1 | questions already had it |
| **Sequence question type** | 0.25.0 | drag-to-order; bumped `.qbx` FormatVersion → 2 |
| **APK download QR (desktop GitHub tab)** | 0.26.0 b8 | QRCoder; link in desktop settings, not the .qbx |
| **MAUI Android player** | 0.26.0 | read-only take + flash-card review; shares Core |
| ├ Study Cards review (mobile) | 0.26.0 b4 | Core FlashDeck |
| ├ Attempt history (mobile) | 0.26.0 b5 | `history.json` in the app sandbox |
| ├ Pause / resume (mobile) | 0.26.0 b6 | `paused-attempts.json`; back-button offers Pause |
| ├ Formatted description | 0.26.0 b10 | HtmlToText (was showing raw tags) |
| ├ Per-identity history & paused | 0.26.0 b10 | scoped by normalized email; legacy records shown to all |
| └ **Quiz library** | 0.26.0 b12 | kept quizzes; open/import/delete with keep-or-wipe-data |
| **Android CI job** | 0.26.0 b13 | gates the MAUI compile on every push |

### History / paused data model — how deletes and identity interact
Records (attempts and paused sittings) are keyed by **QuizId first, identity
second** (`TakerEmailKey`, a normalized email). The two are independent filters,
which makes the delete behavior predictable:
- **History screen → "Clear all history":** clears only the *currently shown*
  list = this quiz + this signed-in taker (plus legacy no-identity records).
  Other quizzes and other takers are untouched.
- **History screen → delete one attempt:** removes that single record by id.
- **Library screen → "Delete quiz and results":** device-level; wipes that ONE
  quiz's history + paused for **everyone** (all identities), because the quiz
  itself is being removed. Other quizzes untouched.
So: deleting quiz A's history never affects quiz B's; changing the signed-in
email afterwards does not erase anything; loading quiz B still shows quiz B's
history for that email. The only way to lose quiz B's data is to act on quiz B
specifically. (Verified by tracing all three delete paths + modelling.)

### Local data files (all beside the .exe)
- `settings.json` — app + quiz settings
- `history.json` — completed attempts
- `paused-attempts.json` — in-progress sittings (50 cap)
- `question-bank.json` — reusable question pool

### Key design decisions worth preserving

- **Paused attempts snapshot the compiled paper, NOT a seed.** A resumed sitting
  shows exactly what was paused even if the quiz was edited since. The clock
  **stops** while paused, so saving never costs the taker time.
- **Proportional distribution (TotalCount mode)** uses largest-remainder
  (Hamilton) apportionment. **Key proof:** if target ≤ total pool, a section's
  ideal share can never exceed its own pool (that would need target > total), so
  **no capping/redistribution is needed**. Verified over 150,000 random cases:
  exact sum, never exceeds a pool, bigger pool never gets fewer.
- **Section filter applies ONLY under `SelectAtQuizTime`** — a stale selection
  set passed under another scope is ignored, so sections can never be silently
  dropped from a normally-graded quiz.
- **Question bank stores independent clones**, and bank questions are
  **text-only** (images live in a quiz's package; the bank has no package).
  `Clone()` mints a fresh Id via `CopyBaseTo`.

---

## 8. Tooling: build.bat and validate.py

### build.bat — 5 stages
```
[1/5] Cleaning
[2/5] Building
[3/5] Running tests     ← REFUSES to continue if any test fails
[4/5] Publishing portable single-file exe
[5/5] Packaging QuizBuilder vX.Y.Z.B.zip
```
Flags: `--no-test`, `--no-publish`, `--quiet`.
Checks the SDK is on PATH and that the .NET 8 targeting pack exists (else
NETSDK1045) before doing anything.

**The test gate has caught real bugs 6×.** Do not weaken it.

> **Note on docs drift:** `build.bat`'s header comment (previously "as of the
> current slice there is no QuizBuilder.App project") was corrected in b17, and
> README.md was corrected earlier ("slice 1 of 4, no UI yet", "39/39 tests",
> `ThemeService`/`INavigationService` "have no implementations" were all stale).
> Docs have drifted before while the code moved; if you resume after a long gap,
> distrust prose and check the code.

### tools/validate.py — 12 static checks
Each was added after a distinct silent-failure class bit us:

1. `check_xml` — XML/JSON well-formedness
2. `check_batch` — batch `goto` targets exist
3. `check_xaml_classes` — XAML `x:Class` ↔ code-behind
4. `check_pack_uris` — Pack URI ↔ AssemblyName
5. `check_resource_keys` — every `DynamicResource` key is defined ← **caught a real bug in 0.20.0**
6. `check_collating_assertions` — zero-weight-needle assertions
7. `check_itemssource_types` — `ItemsSource` ↔ collection type
8. `check_call_signatures` — Core interface signatures
9. `check_markup_extensions` — XAML markup-extension escaping
10. `check_attached_properties` — attached-property Get/Set pairs
11. `check_datacontext_shadowing` — DataContext shadowing
12. `check_deterministic_newlines` — bans `AppendLine`/`Environment.NewLine` in
    Core (allowlists HtmlExporter/WordExporter)

### Every-delivery checklist
1. Bump `version.json`
2. Update `HelpViewModel` version history honestly
3. Normalise build.bat CRLF:
   `open('build.bat','rb').read().replace(b'\r\n',b'\n').replace(b'\n',b'\r\n')`
4. `python3 tools/validate.py` → must be ALL CHECKS PASSED
5. Zip excluding `bin/ obj/ .vs/ *.user .build-preserve/ node_modules/`
6. **Re-unzip to /tmp and re-run the validator on the SHIPPED copy**
7. `present_files`

---

## 9. ISSUES ENCOUNTERED — the recurring failure pattern

**The domain logic has been consistently clean. The AI's own scaffolding is what
breaks.** Every build failure in this project came from the assistant's helper
code, checkers, or object initializers — never from a wrong algorithm. This
creates *false confidence*: the checks pass, then the real compiler disagrees.

### Actual build failures (all caught by the user's Windows build)

| Failure | Cause | Lesson |
|---|---|---|
| `CS8622` nullability | `GetImage` param needed widening to `string?` | — |
| Deleted `Letter()` method | bad `str_replace` anchor (used a method body as the anchor) | anchor on unique signatures |
| Small JPEGs rejected | `ImageDimensions` had a flat 24-byte floor | per-format bounds (PNG 24, JPEG 4) |
| `CS0535` CountingCompiler | changed `IQuizCompiler` signature; checked **callers** but not **implementers** | **when changing an interface, check IMPLEMENTERS too** |
| `CS9035` missing required members | built `CompiledQuiz` outside the compiler, missed `PassPercentage` + `PassMarkBasis` | **when constructing a type with `required` members outside its usual home, enumerate ALL required members** |
| `xUnit2029` warning | `Assert.Empty(x.Where(...))` | use `Assert.DoesNotContain(x, pred)` |
| Pause/resume showed the answer | `PausedAttemptPaper` carried `MatchingOptions` but not `SequencePresentation`; a resumed sequence fell back to correct order | **when adding a presentation projection, persist it through the paused snapshot too** |
| Word answer-key test wrong | test expected `->` but Word XML-escapes `>` to `-&gt;` | assert on the escaped form; escaping is correct behaviour |
| Excel 1-item-sequence test wrong | assumed `Success==true` for an all-skipped file | an all-skipped import reports failure; pair the bad row with a valid one |
| CI red on first run | Restore step named **two** projects on one `dotnet restore` (MSB1008) | restore the Tests project only (Core comes via project ref); never build the Windows App on the Linux runner |

**NEW THIS ARC — bugs caught by RUNNING tests in-sandbox, not just compiling.**
The pause/resume answer-leak and both test-logic errors were caught by actually
executing the suite in the sandbox (see §11) before the user pushed. This is a
meaningfully stronger net than the old "compiles clean" bar. Prefer it.

### Self-checks now in the pre-package routine
1. **Unresolved-local-call scan** per edited file.
2. **Interface-implementer check** when changing any interface (greps every file
   referencing it — this is what would have caught `CountingCompiler`).
3. **Required-member check** when constructing a type with `required` fields
   outside its usual home (would have caught `CompiledQuiz`).

**Note on false positives:** these greps routinely flag BCL types, constructors,
and hand-built nested VMs (`QuestionRowViewModel`, `TakeChoiceViewModel`). Verify
each flag before "fixing" it — several audits produced flags that were correct
code.

### Deliberately NOT added
Validator checks for compiler-caught classes (CS8622, symbol resolution,
required-members) were considered and **rejected as fragile over-reach**. The
compiler is the right tool for those; the validator covers what the compiler
cannot see (XAML keys, batch labels, binding names).

---

## 10. Code-level traps (these cost real debugging time)

Things that are not obvious from reading the code and have bitten before.

### Raw-string interpolation braces
Both exporters emit CSS/JS, which is full of `{` and `}`.

- `HtmlExporter.Css()` and `QuizWebExporter.Css()` use **`$$"""`** (interpolated).
  In these, literal braces must be **doubled**: `{{` and `}}`. Interpolation
  holes are `{{Num()}}`.
- `QuizWebExporter.GraderScript()` uses a **plain `"""`** raw string. Braces and
  `${...}` are **literal** — do NOT double them. This is JS template-literal
  territory and doubling would corrupt it.

Getting this backwards produces output that looks fine in C# and is broken in the
browser. Check which form a method uses before editing it.

### `RelayCommand.RaiseCanExecuteChanged()` is STATIC
It calls `CommandManager.InvalidateRequerySuggested()`, which re-queries **every**
command. There is no per-command refresh. Call it once after a batch of state
changes, not in a loop.

### (MAUI) CommunityToolkit `[RelayCommand(CanExecute=…)]` caches — a mobile trap
Different toolkit from the WPF one above. In `QuizBuilder.Player`, a generated
`RelayCommand` caches its `CanExecute` result and only re-evaluates when
`NotifyCanExecuteChanged` fires. If the `CanExecute` predicate depends on state
that is set **during a one-time refresh** (e.g. `QuestionCount` set once at
import), the initial evaluation can run while that state is still default, and
the command latches disabled forever — this was the real "Start Quiz does
nothing" bug. **Rule for the player: do not gate a command with a computed
`CanExecute` over refresh-set state; drop the gate and validate inside the
command body instead.** (Commands that gate on a property which changes *after*
load, like the take-screen `Index`, are fine because the change fires the notify.)

### Deterministic newlines in Core
`validate.py` check #12 **bans** `StringBuilder.AppendLine()` and
`Environment.NewLine` in Core, because they emit `\r\n` on Windows and `\n`
elsewhere — which broke tests that asserted on exact output.
**Allowlisted exceptions:** `HtmlExporter` and `WordExporter` (their output is
markup where the platform newline is harmless).

### `System.Text` is not implicit in Core
Core has ImplicitUsings on, but `System.Text` is **not** in the default set.
`StringBuilder` needs an explicit `using System.Text;`.

### JSON `<` escaping is a feature, not a bug
The default `System.Text.Json` encoder escapes `<`, `>`, `&`. This is why
embedding `quiz.json` inside a `<script>` tag in the web export is safe. Do not
"fix" it with `UnsafeRelaxedJsonEscaping`.

### Enum ordering matters twice
Enums persist **by name** (`JsonStringEnumConverter`), so reordering will not
corrupt saved files. **But** the first value is `default()` for any settings file
missing that key. `FlashCardSource.Quiz` and `PassMarkBasis.QuestionCount` must
stay first to preserve existing behaviour.

### `MoveSection` / `MoveQuestion` clamp their index
Both use `Math.Clamp`, so drag-and-drop dropping past the last row is safe and
dropping onto self is a no-op. Callers do not need to guard.

---

## 11. The AI working environment (for the next session)

This is what the assistant has available — useful for planning verification.

- Working dir: `/home/claude/QuizBuilder/`
- Deliverable path: `/mnt/user-data/outputs/QuizBuilder.zip`
- **Node v22 with jsdom** in `/home/claude/node_modules` — this is how the web
  export's JS grader and countdown timer were verified (build a fake DOM, run
  the exported HTML's script, assert on results). Reuse this for any further
  web-export work.
- Python 3 — used for logic models before writing C#, and for `tools/validate.py`.
- **A .NET 8 SDK CAN be bootstrapped in-sandbox** (discovered this arc): apt has
  `dotnet-sdk-8.0`; `apt-get download` the debs + deps and `dpkg-deb -x` them
  into a prefix. NuGet is still blocked, so the two Core package DLLs are
  referenced directly from the SDK folder, and Core is compiled with `csc`
  against the net8 ref pack. Tests were run via a hand-written xUnit stub +
  reflection runner (`Fact`/`Theory`/`Assert`). **This let 59 tests actually
  RUN and pass in-sandbox before the user pushed** — a big step up from
  "compiles". The WPF App still cannot be built here (net8.0-windows). Reuse
  this approach for Core/Tests verification.
- `api.github.com` and the Ubuntu apt feed are reachable; most other domains
  (incl. nuget.org) are not.

---

## 12. Last full audit result (v0.20.1)

All 7 checks clean:
1. DI graph — 55 registered types, all constructor deps resolve
2. Every interface has exactly one implementation and is registered
3. All XAML bindings resolve (row-scoped and `DataContext.X` flagged items were
   false positives)
4. Core invariants hold (2 refs, Tests≠App, no WPF in Core, correct TFMs)
5. All features wired end-to-end: setting → compiler/exporter → UI
6. Startup `Load()` called for settings, history, paused attempts, question bank
7. Validator 12/12 green; build.bat gates on tests

---

## 13. MAUI companion app (Android — SHIPPED; iOS deferred)

> **STATUS UPDATE (v0.26.0 — Android player IMPLEMENTED).**
> The Android read-only player now exists as `QuizBuilder.Player`
> (`net10.0-android`, MAUI 10). It imports a `.qbx`, captures the taker's first
> name / last name / email, presents all eight question types touch-first,
> grades via Core, and emails a formatted result report to the entered address
> through the device's native mail composer. The three planned blockers below
> are resolved (see the "How the blockers were resolved" note at the end of this
> section). iOS remains deferred (needs a Mac). What follows is the original
> plan, kept for reference and for the iOS work still to come.
>
> **Build it:** `build-android.bat` (Debug APK, installs directly) or
> `build-android.bat release` (signed APK + AAB when `QB_KEYSTORE*` env vars are
> set). PowerShell entry point is `build-android.ps1`. Requires the
> `maui-android` workload: `dotnet workload install maui-android`.
>
> **Not yet verified by a real build** — written without a local .NET 10 /
> Android toolchain, so the first Windows build is the real gate, exactly as the
> critical constraint in §2 demands. The Core→net10 multi-target and the
> compose path are the two things to watch first; the compose path mirrors
> `MobileReadPathContractTests`, which is already green on desktop CI.

**Goal:** a read-only "player" app that imports a `.qbx` and lets the user take
quizzes and flip flash cards on a phone.

### Why this is genuinely feasible
`QuizBuilder.Core` is portable `net8.0` and **WPF-free**. A MAUI project can
reference it directly, so the phone reuses the *same* grading and compilation
logic as the desktop — the two agree by construction rather than by careful
re-implementation.

### Confirmed platform facts (verified against Microsoft docs, 2026)
- MAUI targets **Android, iOS, Mac Catalyst, and Windows** from one C# codebase.
- Minimums: **Android 5.0 (API 21)+**, **iOS 12.2+**.
- MAUI ships in lockstep with .NET (MAUI 10 ↔ .NET 10).
- **A Mac is required to build for iOS** (Apple's rule, any framework).
  Android builds fine on Windows alone.
- Apple's "26" generation (iOS 26 / Xcode 26) is **fully supported on .NET 10**;
  .NET 9 only has partial/servicing support. **Target .NET 10 / MAUI 10.**
- iOS distribution needs an Apple Developer account (~$99/yr).

### Reuse vs. build-new

**Reuse essentially as-is from Core:**
- `QuizPackageService` — reads .qbx (already async/stream-based)
- `QuizCompiler` — selection modes, section filtering
- `QuizGrader` — scoring (**the important one:** identical results across devices)
- `FlashDeck` — flash-card building
- `Question` model + polymorphic JSON

**Must be written new for mobile:**
- Touch-first pages: import → quiz list → take quiz → flash cards
- Image loading (desktop's `BytesToImageConverter` is WPF-specific; MAUI needs
  its own — small)
- File-import UX (share sheet, cloud drive, email attachment)
- Timer *display* (the countdown logic is portable; only the UI is new)

### Known blockers to resolve early

1. **TFM alignment.** Core is `net8.0`; MAUI 10 wants `net10.0`. Either bump Core
   or multi-target it. Mechanical, but verify — do not assume.

   **DECISION (2026, deferred deliberately):** stay on `net8.0` for now; make Core
   `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>` (plural) *when MAUI work
   begins*, not before. Rationale: the desktop app keeps building on `net8.0`
   while MAUI gets `net10.0` from the **same source** — a side-by-side, verifiable
   move rather than a big-bang cutover. Once MAUI is stable, drop `net8.0` and put
   the WPF app on `net10.0` too (one line). **net8 EOL is Nov 2026**, so this must
   happen before then regardless — but there is runway, and no capability in net10
   is needed by a local WPF tool, so there is no reason to rush it ahead of MAUI.

   **Audit already done:** Core was scanned for anything blocking a newer TFM —
   no WPF/Drawing/Win32/Registry, no removed APIs (BinaryFormatter/WebClient/etc.),
   reflection is version-safe and avoids `Assembly.Location` (single-file safe).
   The one Windows dependency (DPAPI, blocker 3) is isolated behind a guarded shim,
   and its package publishes for 9.x/10.x. **The multi-target is expected to be a
   one-line change; the audit found no code migration needed.** See also
   `MobileReadPathContractTests` — pins the load/compile/grade + sandbox-storage +
   no-DPAPI path so a Core change that breaks mobile fails on desktop CI.

2. **Storage paths — the biggest one.** Four Core services write beside
   `AppContext.BaseDirectory`, which has no equivalent on a phone:
   - `SettingsService` → `settings.json`
   - `AttemptHistoryService` → `history.json`
   - `PausedAttemptService` → `paused-attempts.json`
   - `QuestionBankService` → `question-bank.json`

   Each already takes an **optional `overrideDirectory` constructor parameter**
   (used by the tests), so the seam exists — a MAUI host can pass
   `FileSystem.AppDataDirectory`. **Verified present on all four.** Two details:
   - `SettingsService` also takes a `TokenProtector` (see blocker 3).
   - `AttemptHistoryService` calls `GetExecutableDirectory()`, but that is a
     one-line wrapper returning `AppContext.BaseDirectory` — so all four resolve
     identically. No inconsistency; do not "fix" it.

3. **⚠️ Core is WPF-free but NOT fully platform-neutral.**
   `TokenProtector` / `ProtectedDataShim` use **Windows DPAPI**
   (`System.Security.Cryptography.ProtectedData` — one of Core's 2 packages).
   It is already guarded: the DPAPI call sits inside `if (OperatingSystem.IsWindows())`
   and throws a clear `CryptographicException` ("Machine-bound protection
   requires Windows. Choose passphrase mode instead.") elsewhere, so it
   **degrades gracefully rather than crashing** — there is a passphrase mode.

   For a player app this is likely a non-issue: token protection exists only for
   the GitHub publish feature, which a read-only mobile app does not need. But
   the type is still *referenced* from Core, so either accept the dependency,
   trim it, or keep GitHub publishing out of the mobile build.

4. **Authoring is out of scope.** Read-only player is the right split:
   build on desktop, take on mobile.

### Recommendation
**.NET MAUI, read-only player, sharing `QuizBuilder.Core`, targeting .NET 10.**

**Start this in a NEW CHAT.** Bring: this handoff, the .qbx format (§6), and the
"Core is portable/WPF-free" invariant. The new chat will also need the same
constraint acknowledged: the assistant cannot build or run a MAUI app either, so
the same write → verify-by-model → user-builds loop applies, with the added
wrinkle that mobile UI is much harder to verify statically than pure logic.

### How the three blockers were resolved (v0.26.0)

1. **TFM alignment.** Core is now `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>`.
   The two package refs (`ProtectedData`, `DI.Abstractions`) are TFM-conditional
   so net8 stays byte-for-byte identical and net10 pulls matching-major
   assemblies. Desktop App (`net8.0-windows`) and Tests (`net8.0`) reference Core
   by project path and auto-resolve its net8 output — no change to them. The
   player's `net10.0-android` resolves Core's net10 output. The `.sln` lists the
   player with `ActiveCfg` but **no `Build.0`**, so `dotnet build` on the desktop
   CI runner (no MAUI workload) skips it and stays green; an Android CI job with
   the workload builds it explicitly.

2. **Storage-path adaptation.** The player never lets Core write "beside the exe".
   `QbxImporter` copies the imported `.qbx` into `FileSystem.AppDataDirectory`
   (the app sandbox) and hands Core that path. Core's `QuizPackageService`
   already reads from a supplied `filePath` and holds images in-memory
   (`GetImage`), so nothing in Core needed the `overrideDirectory` seam for the
   read-only player.

3. **DPAPI / `TokenProtector`.** Sidestepped entirely. The player constructs only
   `QuizPackageService`, `QuizCompiler`, and `QuizGrader` directly — the exact
   trio in `MobileReadPathContractTests` — none of which touch `TokenProtector`,
   `SettingsService`, or the DI graph that would pull in DPAPI. `ProtectedData`
   is still referenced by Core (so it compiles) but its Windows path is never
   taken on Android.

**Mobile-new pieces actually written:** touch-first pages (identity → home/import
→ take → results); a MAUI `BytesToImageSourceConverter` (the promised small
per-host converter); file-import UX via `FilePicker` + Android VIEW/SEND intent
filters (`IncomingFileHandler` + `PlatformUri` ContentResolver opener); eight
per-type answer presenters behind a `DataTemplateSelector`; and a native-mail
results composer (`ResultsEmailService`). Design tokens follow the UI/UX Pro Max
rules (semantic light/dark brushes, 48dp targets, one CTA per screen, inline
validate-on-blur). Flash-card review was **not** built this pass — the player
covers quiz-taking only; study-card review is the obvious next mobile slice.

### Mobile status after first device run (v0.26.0)

The player builds green, deploys to an Android emulator, and runs end to end:
identity capture → `.qbx` import → take (all eight question types) → grade via
Core → results. Scoring is Core's, so it matches desktop by construction. This
proves the whole shared-Core premise on-device.

Toolchain notes learned the hard way (all now handled by `build-android.ps1`):
the machine needs a **stable .NET 10 SDK** with `global.json` pinned to it (a
.NET 11 preview SDK pulls a mismatched net11 workload band); the **maui-android
workload**, the **Android SDK** and a **JDK** are separate installs the workload
does not bundle (the script detects all three and the API-36 platform, and
accepts licences); and a hand-installed **debug APK crashes** with "No
assemblies found … Fast Deployment" unless built with
`-p:EmbedAssembliesIntoApk=true` (the script now does this) or deployed via
`dotnet build -t:Run`.

**Bug fixed on-device:** the Android back button used to pop the take page and
destroy the in-progress `TakeSession`, restarting the quiz. `TakePage` now
overrides `OnBackButtonPressed` to confirm before leaving, and hides the Shell
nav bar so there is no stray back arrow. (This is a stopgap; real pause/resume
below supersedes it.)

### Every fix applied this session (chronological — the build-up to a running app)

Environment/toolchain (all now automated in `build-android.ps1`, so they are
"solved" but recorded here because they WILL recur on a fresh machine):
1. **SDK band mismatch.** Machine had only a .NET 11 preview SDK; `global.json`
   rolled forward to it, so `maui-android` pulled a net11 preview workload band
   against a `net10.0-android` project. **Fix:** installed the stable .NET 10 SDK
   and pinned `global.json` to `10.0.100` (`rollForward: latestFeature`,
   `allowPrerelease: false`). Canary: `dotnet --version` in the repo folder must
   print `10.0.x`.
2. **Concurrent-installer lock (`0x00000652`).** Running the SDK installer and
   the workload install at once wedged Windows Installer. **Fix:** reboot, then
   run installers one at a time.
3. **Missing MAUI workload / Android SDK / JDK / API-36 platform** — four
   separate "XA5300 / XA5207" failures, each a piece the workload does not
   bundle. **Fix:** the script now detects the Android SDK
   (`%LOCALAPPDATA%\Android\Sdk`), the JDK (Android Studio's `jbr`), and the
   API-36 platform (auto-installs via `InstallAndroidDependencies`), passing
   `AndroidSdkDirectory`/`JavaSdkDirectory` explicitly and accepting licences.
4. **Brittle workload detection** in the script gave a false "not installed"
   right after a successful install. **Fix:** read
   `dotnet workload list --machine-readable` (JSON) with a text-scan fallback;
   added a `-SkipWorkloadCheck` escape hatch.
5. **Hand-installed debug APK crashed** with "No assemblies found … Fast
   Deployment. Exiting." **Fix:** the debug build now sets
   `-p:EmbedAssembliesIntoApk=true` so the APK is self-contained; alternatively
   deploy with `dotnet build -t:Run` (see commands below).

Code fixes (real compiler/runtime issues in the new player):
6. **`--` inside XML comments** in `QuizBuilder.Core.csproj`, `Colors.xaml`, and
   (missed on the first sweep) `AndroidManifest.xml` — illegal XML, breaks the
   build. **Fix:** replaced with em-dashes; **widened `validate.py`'s XML check
   to cover `.xml`/`.manifest`** so this class can never reach a build again.
7. **CS8796** — value-returning partial method `PlatformUri.OpenReadPlatformAsync`
   lacked an accessibility modifier. **Fix:** `private static partial` on both
   halves.
8. **CS0103** — `MainActivity` referenced `IncomingFileHandler` without
   `using QuizBuilder.Player.Services;`. **Fix:** added the using.
9. **CS0618** — `Page.DisplayAlert` is obsolete in MAUI 10. **Fix:** switched to
   `DisplayAlertAsync`.
10. **CS8604** — possible null `uri.ToString()` passed to `OfferAndroidUri`.
    **Fix:** null-guard the string before the call.
11. **Start Quiz button dead** (the on-device bug). The `[RelayCommand(CanExecute=
    nameof(CanStart))]` gate cached its result from when `QuestionCount` was still
    0 (before import completed), latching the button disabled. **Fix:** removed
    the `CanExecute` gate entirely and validate *inside* `StartAsync` (immune to
    notification timing, and it tells the user why if a quiz has no questions).
    **General lesson for the next session:** avoid computed `CanExecute` that
    depends on state set during a one-time refresh; validate in the command body.
12. **Android back button destroyed the attempt** (see paragraph above).

All code fixes are in the tree and the shipped `QuizBuilder_v26.zip`. The desktop
build stayed green throughout (Core multi-target verified:
`Core net8.0`, `Core net10.0`, `Tests net8.0`, `App net8.0-windows` all build).

**✅ RESOLVED in build 3 — kept for history.** The fix landed and is NOT
either candidate below; see §0 "Build 3 — CI test-isolation fix." Short version:
the real cause was xUnit **parallelism** (the collection is the unit of
parallelization; classes default to their own collection and run concurrently),
not ordering. The fix puts every `ProtectedDataShim`-mutating class into one
shared collection (`ProtectedDataShimCollection`) so they serialize and the
throwing shim can never be active during `MachineBound_RoundTripsToken`. The
MachineBound test keeps Linux coverage via its XOR shim (candidate (b), skipping
off-Windows, would have thrown that coverage away — rejected). Original note
follows for context.

**⚠️ LATENT CI FLAKE — fix early in the next session.** CI (`core-tests`,
ubuntu-latest) is **green as of the latest push (611–612/612 depending on test
ordering)**, but there is a real **test-isolation bug** that makes one test
non-deterministic: `TokenProtectorTests.MachineBound_RoundTripsToken` can fail
with `PlatformNotSupportedException: No DPAPI on this platform`. It flaked RED on
one push this session, then passed on the next with no code change — that is the
tell. **Not a product bug, not caused by the MAUI work.**
`MobileReadPathContractTests` installs a **process-global DPAPI-shim test
double** (one that throws "No DPAPI on this platform" to prove the mobile path
never calls DPAPI). Depending on xUnit's test ordering, that global can leak into
`MachineBound_RoundTripsToken`, which genuinely needs DPAPI, and it throws. DPAPI
is Windows-only, so this test never belonged on a Linux runner at all. Two valid
fixes (read both test files first): (a) scope the shim override in
`MobileReadPathContractTests` so it is reset in a finally/Dispose and cannot
leak; or (b) guard `MachineBound_RoundTripsToken` to skip off-Windows
(`OperatingSystem.IsWindows()` or `[SkippableFact]`) — **(b) is likely the
correct fix** since the assertion is Windows-specific. Green today ≠ fixed;
make it deterministic before it flakes on a push that matters. Existed latent
before v0.26.0; the multi-target changed test ordering enough to expose it.

**Exact commands used to build and deploy to an Android emulator** (so the next
session doesn't re-derive them):

```powershell
# One-time PATH setup so 'adb' resolves (platform-tools ships with the SDK):
[Environment]::SetEnvironmentVariable("Path", $env:Path + ";$env:LOCALAPPDATA\Android\Sdk\platform-tools", "User")
# (reopen the shell afterwards)

# Confirm the emulator is up and visible before install/push:
adb devices          # want: emulator-5554   device

# FAST DEV LOOP — build, deploy (both APK + assemblies), and launch in one step.
# This is the reliable path; it handles Fast Deployment so the app actually runs:
dotnet build .\QuizBuilder.Player\QuizBuilder.Player.csproj -t:Run -f net10.0-android -c Debug `
  "-p:AndroidSdkDirectory=$env:LOCALAPPDATA\Android\Sdk" `
  "-p:JavaSdkDirectory=C:\Program Files\Android\Android Studio\jbr"

# STANDALONE APK — build a self-contained APK, then sideload it by hand.
# build-android.ps1 already sets EmbedAssembliesIntoApk=true, so this APK runs
# when installed directly (without it, a hand-installed debug APK aborts with
# "No assemblies found … Fast Deployment"):
.\build-android.bat
adb install -r ".\QuizBuilder.Player\bin\Debug\net10.0-android\com.severdthumbz.quizplayer-Signed.apk"

# Push a .qbx onto the emulator so the in-app file picker (Downloads) can see it:
adb push "C:\path\to\Some Quiz.qbx" /sdcard/Download/

# When the app crashes on launch, capture the managed exception:
adb logcat -c        # clear, then reproduce the crash, then:
adb logcat -d > crash.txt
Select-String -Path crash.txt -Pattern "AndroidRuntime|Unhandled managed|at QuizBuilder" | Select-Object -First 40
```

The emulator itself needs the **Windows Hypervisor Platform** enabled (Device
Manager shows a red "Enable" banner otherwise) and a **reboot**; prefer a
**stable API 34/35 image** over a preview (the machine had an API 37 "CinnamonBun"
preview image, which mixes app bugs with preview-OS bugs). The emulator usually
has **no mail app**, so the email-results composer will report "no mail app" —
test that feature on a real phone.

### NEXT MOBILE SESSION: tier-1 offline features (✅ ALL BUILT & CONFIRMED — builds 4–6)

**Status: complete and confirmed on-device.** All three (Study Cards b4, history
b5, pause/resume b6) build in CI (the android-build job) and the maintainer has
run them on the emulator. The back-button "pause instead of leaving" follow-on is
also done (b6). The original spec is kept below as the record of what was asked
and how Core supported it.

Four things were requested after the first run. The back-button bug is done. The
other three are real features for a **fresh chat** (bring HANDOFF.md). The
data-location question was decided: **tier 1 — local on the device only.** No
backend, no accounts; matches the app's offline/no-cloud invariant, and the
existing email-results feature already covers getting a result to an instructor.
(Tier 2 = add file export/import to bridge devices; tier 3 = cloud sync, a
separate product with a backend/auth/privacy surface — explicitly out of scope.)

The happy news: **Core already models all of this.** The work is wiring, not
design. Build order:

1. **Study Cards review screen.** Terminology: "Study Cards" (NOT "Flip Cards").
   The `.qbx` already carries them; the desktop `StudyCardsView` is the
   reference. Add a home-screen choice ("Take Quiz" vs "Review Study Cards") and
   a card-flip UI. Self-contained; no persistence needed for a first cut.

2. **Attempt history (local).** Core has it ready:
   - `IAttemptHistoryService` / `AttemptHistoryService(string? overrideDirectory)`
     — construct it with `FileSystem.AppDataDirectory` and it writes
     `history.json` to the sandbox. Same `overrideDirectory` seam SettingsService
     uses; no Core change needed.
   - `AttemptRecordBuilder.Build(quizId, quizTitle, result)` converts the
     `AttemptResult` the player already produces into a storable `AttemptRecord`.
     So after grading: `history.Add(AttemptRecordBuilder.Build(doc.Id, title, result)); history.Save();`
   - `AttemptRecord`/`AttemptQuestionRecord` are deliberately plain get/set (not
     `required`) for forward-compatible reading — do not "tidy" that.
   - New work: register the service (with the sandbox dir) in `MauiProgram`, call
     it on the results screen, and add a history list screen (per quiz via
     `ForQuiz(quizId)`, newest first) with a per-attempt detail view.

3. **Pause / resume.** Core has `IPausedAttemptService` /
   `PausedAttemptService(string? overrideDirectory)` writing
   `paused-attempts.json`, plus the `PausedAttempt`/`PausedSection`/
   `PausedQuestion` snapshot model — self-contained (stores the presented paper,
   shuffled matching options, sequence presentation, and answers so far), so a
   resumed sitting shows exactly what was paused even if the quiz is later
   edited. New work: a "Pause" action on the take screen that snapshots the
   `TakeSession` into a `PausedAttempt` and saves it; a "Resume" entry on the
   home/quiz screen that rebuilds a `TakeSession` from the snapshot; and make the
   back-button confirm dialog offer "Pause instead of leaving" once this exists.
   The clock is time-spent (seconds), not wall-clock — pausing must not cost the
   taker time.

Mapping mobile ↔ Core snapshot needs care: the player's `TakeSession`/
`QuestionPresenter` layer must translate to/from `PausedQuestion.Answer`
(`QuestionAnswer`) and carry `MatchingOptions`/`SequencePresentation` so a
resumed matching/sequence question keeps its shuffle (otherwise resume hands the
taker the correct order). Model this in Python first, like the grading port.

**Still to do beyond tier 1:** iOS target (needs a Mac); an Android CI job that
installs `maui-android` and runs `build-android.ps1`; replace the placeholder
app icon/monogram; test the email-results composer on a real phone (the emulator
usually has no mail app).

---

## 14. Other candidate features (not started)

Ranked by value, from the competitor analysis:

1. **Drag-and-drop ordering/sequence question type** — highest value. Closes a
   real gap vs. iSpring (14 types vs. our 7), reuses the grading model, and
   works on desktop + web export + future mobile.
2. **More question types** — hotspot (click an image region), numeric (answer
   within a tolerance).
3. **Question bank import/export** — share or back up the bank; builds directly
   on the existing JSON store.
4. **Question bank images** — the deliberate limitation noted in §7 (Feature inventory).
5. **Multiple tags / difficulty** on bank entries (currently one free-text
   category).
6. **Printable answer key** — a graded key alongside the quiz export.
7. **Audio/video in questions** — bigger lift; competitors have it.

### Spec'd but never built (old backlog)
- `push-to-github.bat` + `.ps1`
- A Windows job in the CI workflow

---

## 15. Working style that has worked

- User is terse, approves fast, and pastes build logs back.
- AI ports tricky logic to Python/JS and **runs it** before writing C#.
- AI is candid that its own checkers are a false-confidence source.
- AI owns mistakes plainly, without over-apologising, and states what process
  change prevents a repeat.
- Every delivery ends with `present_files` on the zip and a short, honest summary
  of what was verified vs. what only the Windows build can prove.
