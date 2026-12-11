using QuizBuilder.Core.Models;

namespace QuizBuilder.Core.Interfaces;

/// <summary>
/// What the pass mark is a percentage OF.
///
/// These genuinely disagree on a weighted paper. Three 1-point MC questions
/// plus one 10-point essay: a student who aces the MC and skips the essay has
/// 75% of the questions right but only 23% of the marks. Neither answer is
/// wrong -- they are different assessments -- so the author picks.
/// </summary>
public enum PassMarkBasis
{
    // Order matters twice over: it is the default (first == ordinal 0) and,
    // although JsonStringEnumConverter persists these by NAME so reordering
    // will not corrupt saved files, inserting a value before QuestionCount
    // would change default(PassMarkBasis) for any settings.json lacking the
    // key. Append new values; do not insert.

    /// <summary>
    /// A percentage of the questions answered correctly. Weight-blind: a
    /// 10-point essay counts the same as a 1-point true/false.
    /// </summary>
    QuestionCount,

    /// <summary>
    /// A percentage of the paper's total points. Respects question weighting.
    /// </summary>
    TotalPoints
}

/// <summary>
/// Where the Flash Cards tab draws its cards from.
/// </summary>
public enum FlashCardSource
{
    // Persisted by name (JsonStringEnumConverter), so reordering is safe -- but
    // the first value is default() for any settings.json lacking the key, so
    // Quiz staying first keeps existing files behaving as they did before study
    // cards existed: quiz questions only.

    /// <summary>The quiz's questions and their answers. The original behaviour.</summary>
    Quiz,

    /// <summary>Only the hand-authored study cards.</summary>
    StudyCards,

    /// <summary>Both, quiz questions followed by study cards.</summary>
    Both
}

public enum GradingScope
{
    /// <summary>Every section is graded.</summary>
    AllSections,
    /// <summary>The user picks sections at quiz time.</summary>
    SelectAtQuizTime
}

public enum QuestionSelectionMode
{
    AllQuestions,
    ExactCountPerSection,

    /// <summary>
    /// A single total across the whole quiz, distributed across sections in
    /// proportion to how many questions each holds. A section too small for its
    /// proportional share simply contributes all it has; the arithmetic never
    /// asks for more than a section contains.
    /// </summary>
    TotalCount
}

public enum ResultsDisplayMode
{
    AfterEachQuestion,
    AtEnd
}

/// <summary>
/// Everything persisted to settings.json, next to the .exe.
///
/// Per-tab settings are namespaced by the owning tab so future additions
/// don't collide. Adding a property is backward-compatible (older files
/// simply deserialize it as the default); renaming one silently resets that
/// value for existing users.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Schema version, for future migrations.</summary>
    public int Version { get; set; } = 1;

    public QuizSettings Quiz { get; set; } = new();
    public ThemeSettings Theme { get; set; } = new();
    public PublishSettings Publish { get; set; } = new();
    public GitHubSettings GitHub { get; set; } = new();
    public ShellSettings Shell { get; set; } = new();
    public AutoSaveSettings AutoSave { get; set; } = new();
    public UndoSettings Undo { get; set; } = new();
    public OnboardingSettings Onboarding { get; set; } = new();

    /// <summary>Opt-in AI grammar review configuration (non-secret; the key is
    /// protected separately). Defaults to Off, so upgrading adds nothing that
    /// reaches the network.</summary>
    public AiReviewSettings AiReview { get; set; } = new();

    /// <summary>Editor conveniences: the special-symbol palette and the
    /// type-shortcut auto-replace list.</summary>
    public EditorSettings Editor { get; set; } = new();

    /// <summary>
    /// Escape hatch for per-tab settings added later without touching this
    /// class. Keys should be namespaced, e.g. "preview.zoomLevel".
    /// </summary>
    public Dictionary<string, string> Extra { get; set; } = new();
}

/// <summary>
/// Settings for inserting special characters (®, ™, ©, —, …) while authoring.
///
/// Two linked conveniences share one place to live:
///   - <see cref="PaletteSymbols"/>: the symbols shown in the "insert symbol"
///     palette, click to insert at the caret.
///   - <see cref="AutoReplacePairs"/>: shortcut -> symbol substitutions applied
///     as you type, e.g. "(R)" -> "®".
///
/// Both start from a curated default set (see <see cref="EditorDefaults"/>) and
/// the user can add their own. We store ONLY the user's additions/removals as a
/// delta against the defaults, so a later change to the defaults still reaches
/// existing users, and a legacy settings.json with no Editor block simply gets
/// the current defaults. All fields are optional with defaults, per the
/// file-format rule (a new required field would break older settings.json).
///
/// Why this exists at all: a symbol pasted from Windows Character Map is often a
/// look-alike codepoint the themed font has no glyph for, so it renders as a
/// tofu box. Inserting from a curated list guarantees the canonical codepoint
/// (® = U+00AE, ™ = U+2122, © = U+00A9), and the app's font fallback covers the
/// rest.
/// </summary>
public sealed class EditorSettings
{
    /// <summary>User-added palette symbols, appended after the defaults.</summary>
    public List<string> CustomSymbols { get; set; } = new();

    /// <summary>Default palette symbols the user has removed (by the symbol
    /// string), so a removal sticks without hard-coding the whole list here.</summary>
    public List<string> RemovedDefaultSymbols { get; set; } = new();

    /// <summary>User-added or user-overridden auto-replace pairs
    /// (shortcut -> symbol). A key equal to a default shortcut overrides it.</summary>
    public Dictionary<string, string> CustomAutoReplace { get; set; } = new();

    /// <summary>Default auto-replace shortcuts the user has disabled.</summary>
    public List<string> DisabledDefaultShortcuts { get; set; } = new();

    /// <summary>Master switch for type-as-you-go auto-replace. On by default.</summary>
    public bool AutoReplaceEnabled { get; set; } = true;

    /// <summary>The palette, defaults + custom, with removed defaults taken out.
    /// Order: surviving defaults first, then custom, de-duplicated.</summary>
    public IReadOnlyList<string> EffectiveSymbols()
    {
        var removed = new HashSet<string>(RemovedDefaultSymbols);
        var result = new List<string>();
        var seen = new HashSet<string>();

        foreach (var s in EditorDefaults.Symbols)
            if (!removed.Contains(s) && seen.Add(s))
                result.Add(s);

        foreach (var s in CustomSymbols)
            if (!string.IsNullOrEmpty(s) && seen.Add(s))
                result.Add(s);

        return result;
    }

    /// <summary>The active shortcut -> symbol map: defaults (minus disabled)
    /// merged with the custom pairs, custom winning on a shared key.</summary>
    public IReadOnlyDictionary<string, string> EffectiveAutoReplace()
    {
        var disabled = new HashSet<string>(DisabledDefaultShortcuts);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (shortcut, symbol) in EditorDefaults.AutoReplace)
            if (!disabled.Contains(shortcut))
                map[shortcut] = symbol;

        foreach (var (shortcut, symbol) in CustomAutoReplace)
            if (!string.IsNullOrEmpty(shortcut))
                map[shortcut] = symbol;

        return map;
    }
}

/// <summary>
/// The built-in defaults for <see cref="EditorSettings"/>. Kept in Core so both
/// the palette and the auto-replace service read one source of truth, and a
/// future addition reaches existing users (settings store only the delta).
/// </summary>
public static class EditorDefaults
{
    /// <summary>The curated palette, canonical codepoints only. Grouped loosely:
    /// legal/marks, typography, math, currency, fractions/superscripts.</summary>
    public static IReadOnlyList<string> Symbols { get; } = new[]
    {
        // Legal / marks
        "®", "™", "©", "℠", "℗",   // ® ™ © ℠ ℗
        // Typography
        "—", "–", "…", "•", "·",   // — – … • ·
        "“", "”", "‘", "’", "§",   // “ ” ‘ ’ §
        // Math / science
        "°", "±", "×", "÷", "−",   // ° ± × ÷ −
        "≠", "≤", "≥", "≈", "√",   // ≠ ≤ ≥ ≈ √
        "²", "³", "→",                        // ² ³ →
        // Currency
        "€", "£", "¥", "¢",             // € £ ¥ ¢
        // Fractions
        "¼", "½", "¾",                        // ¼ ½ ¾
    };

    /// <summary>Default type-as-you-go shortcuts. Case-sensitive, longest match
    /// wins (proven in tools/port/auto_replace_port.py).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> AutoReplace { get; } = new[]
    {
        new KeyValuePair<string, string>("(R)", "®"),    // ®
        new KeyValuePair<string, string>("(C)", "©"),    // ©
        new KeyValuePair<string, string>("(TM)", "™"),   // ™
        new KeyValuePair<string, string>("(SM)", "℠"),   // ℠
        new KeyValuePair<string, string>("-->", "→"),    // →
        new KeyValuePair<string, string>("...", "…"),    // …
        new KeyValuePair<string, string>("+-", "±"),     // ±
        new KeyValuePair<string, string>("(c)", "©"),    // © (lowercase convenience)
        new KeyValuePair<string, string>("(r)", "®"),    // ®
    };
}

/// <summary>
/// Onboarding helpers: the first-run guided tour, the ⓘ hint markers, and the
/// ❔ legend. Both flags are read and written by the OnboardingKit through a
/// DelegateOnboardingStore wired in App startup — the kit never touches this
/// class directly, so Core stays WPF-free.
/// </summary>
public sealed class OnboardingSettings
{
    /// <summary>Master switch for the helpers. Default on, so a new user gets
    /// the tour and hints; turning it off hides them (Replay still works).</summary>
    public bool ShowOnboardingHelpers { get; set; } = true;

    /// <summary>Whether the first-run tour has been completed or skipped. Starts
    /// false so the tour auto-starts once; set true after the first run.</summary>
    public bool HasSeenTour { get; set; }
}

/// <summary>
/// Autosave for the current .qbx session.
///
/// Interval is in MINUTES rather than a change count. "Every N changes" sounds
/// more precise but fires unpredictably -- one drag-reorder can be several
/// model changes, so the user cannot anticipate when a write happens. A clock
/// interval is what people mean by autosave and what they can reason about.
/// </summary>
public sealed class UndoSettings
{
    /// <summary>
    /// Zero disables undo entirely. Offered because snapshots cost memory and
    /// someone on a very large quiz may prefer not to pay it.
    /// </summary>
    public const int MinDepth = 0;

    /// <summary>
    /// Each step is a full serialised copy of the document, so depth is
    /// linear in memory. A hundred steps of a large quiz is already tens of
    /// megabytes; beyond that the cost outweighs any plausible use.
    /// </summary>
    public const int MaxDepth = 100;

    /// <summary>
    /// Deep enough to cover a wrong turn and back out of it, shallow enough
    /// that the memory cost stays invisible on an ordinary quiz.
    /// </summary>
    public const int DefaultDepth = 15;

    public int Depth { get; set; } = DefaultDepth;
}

public sealed class AutoSaveSettings
{
    /// <summary>Below one minute the timer would thrash the disk.</summary>
    public const int MinIntervalMinutes = 1;

    /// <summary>An hour between saves is already barely autosave.</summary>
    public const int MaxIntervalMinutes = 60;

    public const int DefaultIntervalMinutes = 5;

    /// <summary>
    /// Off by default. Autosave silently overwrites the user's file, and doing
    /// that without them having asked is a surprise -- particularly for someone
    /// who opened a .qbx to look at it rather than edit it.
    /// </summary>
    public bool Enabled { get; set; }

    public int IntervalMinutes { get; set; } = DefaultIntervalMinutes;
}

public sealed class QuizSettings
{
    public const int MinPassPercentage = 0;
    public const int MaxPassPercentage = 100;
    public const int DefaultPassPercentage = 50;

    /// <summary>
    /// Fraction of its own points a question must score to count as "correct"
    /// under QuestionCount. Half: an essay marked 6/10 counts, 4/10 does not.
    /// Only relevant to partially-credited types -- multiple choice and
    /// true/false are all-or-nothing anyway.
    /// </summary>
    public const double CorrectAtFraction = 0.5;

    public GradingScope GradingScope { get; set; } = GradingScope.AllSections;

    /// <summary>
    /// Whether the pass mark counts questions or points. Defaults to counting
    /// questions: "get 75% of them right" is what most people mean by a pass
    /// mark, and it only diverges from points on a weighted paper.
    /// </summary>
    public PassMarkBasis PassMarkBasis { get; set; } = PassMarkBasis.QuestionCount;

    /// <summary>
    /// Percentage needed to pass -- of questions or of points, per
    /// <see cref="PassMarkBasis"/>.
    ///
    /// Stored as an int: a pass mark of 62.75% is false precision, and whole
    /// percentages are what anyone actually sets. Clamped on read as well as
    /// on write, because settings.json is hand-editable and a value of 500
    /// there should not make every paper unpassable.
    /// </summary>
    public int PassPercentage
    {
        get => Math.Clamp(_passPercentage, MinPassPercentage, MaxPassPercentage);
        set => _passPercentage = Math.Clamp(value, MinPassPercentage, MaxPassPercentage);
    }

    private int _passPercentage = DefaultPassPercentage;

    public QuestionSelectionMode SelectionMode { get; set; } = QuestionSelectionMode.AllQuestions;

    /// <summary>
    /// Which source the Flash Cards tab uses. Defaults to Quiz, so anyone who
    /// never touches study cards sees exactly the behaviour they had before the
    /// feature existed.
    /// </summary>
    public FlashCardSource FlashCardSource { get; set; } = FlashCardSource.Quiz;

    /// <summary>
    /// Multiplier applied to the flash card's text, on top of whatever the
    /// theme's type ramp already gives. A multiplier rather than a fixed point
    /// size so the setting survives a theme change: pick a bigger theme base
    /// size and the cards scale with it instead of staying pinned.
    /// </summary>
    public double FlashCardTextScale { get; set; } = FlashCardTextScaleDefault;

    public const double FlashCardTextScaleMin = 0.75;
    public const double FlashCardTextScaleMax = 2.5;
    public const double FlashCardTextScaleDefault = 1.0;
    public const double FlashCardTextScaleStep = 0.25;

    /// <summary>
    /// When true (default), study/flash card text auto-fits to fill the card's
    /// blank space without clipping (a short card gets large text, a long one
    /// shrinks to fit). When false, the card uses the fixed
    /// <see cref="FlashCardTextScale"/> multiplier (the manual -/+ zoom). Nullable
    /// with no required attribute so older settings files load (defaulting on).
    /// </summary>
    public bool FlashCardAutoFitText { get; set; } = true;

    /// <summary>
    /// Immediate feedback (study mode): when true, each question gets a "Check"
    /// button during the sitting that grades just that question and reveals
    /// whether it was right, plus the explanation. Off by default (an exam is
    /// graded only at the end). Nullable-safe default for older settings files.
    /// </summary>
    public bool InstantFeedback { get; set; } = false;

    /// <summary>
    /// When true (default), the taker can move back to an earlier question and
    /// change its answer before submitting. When false, the sitting is
    /// forward-only: once you leave a question you cannot return to it -- exam /
    /// first-instinct conditions.
    ///
    /// Immediate feedback overrides this to locked regardless of the value:
    /// having seen "Correct / Not quite" on a question, returning to flip the
    /// answer would make the score meaningless, so back-nav is forced off while
    /// <see cref="InstantFeedback"/> is on. Resuming a paused sitting is
    /// unaffected either way -- resume always reopens where work left off; this
    /// governs only in-sitting navigation. Nullable-safe default so older
    /// settings files load with free navigation, the prior behaviour.
    /// </summary>
    public bool AllowBackNavigation { get; set; } = true;

    /// <summary>
    /// Upper bound on the auto-fit font size in DIP, so a one-word card doesn't
    /// become a billboard. The auto-fit scales UP to this and never clips.
    /// </summary>
    public const double FlashCardAutoFitMaxFontSize = 72.0;

    /// <summary>Section id -> question count, when SelectionMode is ExactCountPerSection.</summary>
    public Dictionary<string, int> QuestionCountPerSection { get; set; } = new();

    /// <summary>
    /// The total questions to include when SelectionMode is TotalCount, spread
    /// proportionally across sections. Zero or negative is treated as "no paper".
    /// A value at or above the quiz's total simply includes everything.
    /// </summary>
    public int TotalQuestionCount { get; set; }

    public bool RandomizeQuestionOrder { get; set; }
    public bool RandomizeAnswerOrder { get; set; }

    /// <summary>
    /// When on, a question's answer explanation (if the author wrote one) is
    /// shown after the quiz is completed. A question with no explanation shows
    /// nothing either way, so this toggle only affects questions that have one.
    /// Defaults to on: an author who takes the trouble to write an explanation
    /// almost always wants the taker to see it.
    /// </summary>
    public bool ShowAnswerExplanations { get; set; } = true;

    /// <summary>Null means no time limit.</summary>
    public int? TimeLimitMinutes { get; set; }

    /// <summary>Default point value per question type, keyed by QuestionKind name.</summary>
    public Dictionary<string, double> DefaultPoints { get; set; } = new()
    {
        [nameof(QuestionKind.MultipleChoiceSingle)] = 1,
        [nameof(QuestionKind.MultipleChoiceMultiple)] = 2,
        [nameof(QuestionKind.TrueFalse)] = 1,
        [nameof(QuestionKind.ShortAnswer)] = 2,
        [nameof(QuestionKind.FillInTheBlank)] = 2,
        [nameof(QuestionKind.Matching)] = 3,

        // Same as matching: both ask the taker to arrange several items rather
        // than pick one, and both award partial credit.
        [nameof(QuestionKind.Sequence)] = 3,

        [nameof(QuestionKind.Essay)] = 10,
    };

    public double PointsFor(QuestionKind kind) =>
        DefaultPoints.TryGetValue(kind.ToString(), out var p) ? p : 1;
}

public sealed class ThemeSettings
{
    public string ActiveThemeId { get; set; } = Theming.BuiltInThemes.AcademicId;

    /// <summary>The user's edited theme, if any. Survives app restarts.</summary>
    public Theming.ThemeTokens? CustomTheme { get; set; }
}

public sealed class PublishSettings
{
    public bool AppendAnswerKey { get; set; } = true;
    public string? LastExportFolder { get; set; }
    public string? LastWebPublishFolder { get; set; }
    public ResultsDisplayMode ResultsDisplay { get; set; } = ResultsDisplayMode.AtEnd;

    /// <summary>Null means "use all selected questions".</summary>
    public int? WebQuizQuestionCount { get; set; }

    /// <summary>Most-recent-first, capped at 10 by SettingsService.</summary>
    public List<string> RecentFiles { get; set; } = new();
}

public sealed class GitHubSettings
{
    public string? RepositoryUrl { get; set; }
    public string? DefaultBranch { get; set; } = "main";

    /// <summary>
    /// How <see cref="EncryptedToken"/> is protected at rest. User-selectable,
    /// because the right answer depends on how the app is actually used:
    /// MachineBound is strongest but does not travel between machines;
    /// Passphrase travels but costs one prompt per session; None never
    /// persists the token at all.
    /// </summary>
    public TokenProtectionMode TokenProtection { get; set; } = TokenProtectionMode.MachineBound;

    /// <summary>
    /// The protected PAT, prefixed with the scheme that produced it
    /// ("dpapi$..." or "pbkdf2$..."). Null when no token is stored, or when
    /// TokenProtection is None (that mode keeps the token in memory only).
    ///
    /// The prefix matters: it lets Unprotect detect a blob written under a
    /// different mode and fail cleanly instead of throwing.
    /// </summary>
    public string? EncryptedToken { get; set; }

    public string? LastCommitHash { get; set; }
    public string? PublishedPagesUrl { get; set; }

    /// <summary>
    /// A link to the mobile player's downloadable APK (typically a GitHub
    /// release asset). Purely a convenience the GitHub tab turns into a
    /// scannable QR so a phone can fetch the app; it is never used to publish
    /// anything. Optional and free-text, so old settings files without it load
    /// unchanged (plain get/set, no required, matching the rest of this model).
    /// </summary>
    public string? ApkDownloadUrl { get; set; }
}

public sealed class ShellSettings
{
    public NavDestination LastActiveTab { get; set; } = NavDestination.QuizBuilder;
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 800;
    public bool WindowMaximized { get; set; }
}

/// <summary>
/// Which AI grammar-review provider is active. The offline spell-checker is
/// always available and unaffected by this; these choices only govern the
/// separate, opt-in AI grammar pass.
/// </summary>
public enum AiProvider
{
    /// <summary>No AI grammar review. The default — a fresh install does nothing
    /// AI-related, and no quiz content ever leaves the device.</summary>
    Off,

    /// <summary>
    /// A local or self-hosted endpoint that speaks the OpenAI chat-completions
    /// shape (e.g. Ollama, LM Studio, LocalAI). Listed first deliberately: it
    /// keeps content on the user's own machine/network, preserving the app's
    /// offline character while still offering AI review.
    /// </summary>
    LocalEndpoint,

    /// <summary>
    /// Anthropic's Claude API. The turnkey cloud option. Using it sends the
    /// scoped quiz text to Anthropic's servers — the settings UI states this
    /// plainly, since it crosses the app's otherwise-offline boundary.
    /// </summary>
    Claude,

    /// <summary>
    /// GrammarBot (grammarbot.io) — a dedicated grammar/spell API that speaks its
    /// own request/response shape (form-encoded in, a LanguageTool-style
    /// matches[] out), NOT the OpenAI chat shape. Has its own adapter; the saved
    /// AI-review key is its API key. Sends scoped quiz text to GrammarBot.
    /// </summary>
    GrammarBot,

    /// <summary>
    /// A user-supplied endpoint that speaks the OpenAI chat-completions shape
    /// (same wire format as <see cref="LocalEndpoint"/>, but typically a remote,
    /// authenticated service). The user provides the base URL (in
    /// <see cref="AiReviewSettings.CustomEndpointUrl"/>), the model, and an API
    /// key (the saved AI-review key, sent as a Bearer token). For OpenAI-style
    /// services GrammarBot is NOT one of these — it has its own option above.
    /// </summary>
    Custom,
}

/// <summary>
/// Configuration for the opt-in AI grammar review. The API key is NOT here — it
/// is protected separately (DPAPI, machine-bound) and stored under its own key
/// in <see cref="AppSettings.Extra"/>, never in plaintext in this model. This
/// class holds only non-secret selection/endpoint data, safe to sit in
/// settings.json as-is.
/// </summary>
public sealed class AiReviewSettings
{
    /// <summary>The active provider. Off by default.</summary>
    public AiProvider Provider { get; set; } = AiProvider.Off;

    /// <summary>
    /// Base URL for <see cref="AiProvider.LocalEndpoint"/> (e.g.
    /// "http://localhost:11434/v1"). Ignored for other providers. Free-text so
    /// old settings files without it load unchanged.
    /// </summary>
    public string? LocalEndpointUrl { get; set; }

    /// <summary>
    /// Base URL for <see cref="AiProvider.Custom"/> — a remote OpenAI-style
    /// chat-completions endpoint. Ignored for other providers. Separate from
    /// <see cref="LocalEndpointUrl"/> so switching between a local server and a
    /// custom remote one doesn't overwrite the other's address. Free-text so old
    /// settings files without it load unchanged.
    /// </summary>
    public string? CustomEndpointUrl { get; set; }

    /// <summary>
    /// Model name to request. For Claude, a model id (e.g. a Claude model
    /// string); for a local or custom endpoint, whatever that server names the
    /// model. Ignored by GrammarBot (it has no model selection). Optional; the
    /// provider supplies a sensible default when null.
    /// </summary>
    public string? Model { get; set; }
}

/// <summary>
/// Loads and saves <see cref="AppSettings"/> to settings.json beside the
/// executable. Never touches %AppData% or the registry: the app is portable.
/// </summary>
public interface ISettingsService
{
    AppSettings Current { get; }

    /// <summary>Full path to settings.json, for display in the UI.</summary>
    string SettingsFilePath { get; }

    event EventHandler? SettingsChanged;

    void Load();
    void Save();

    /// <summary>Adds a path to the recent list, de-duplicating and capping at 10.</summary>
    void AddRecentFile(string path);

    /// <summary>
    /// Encrypts and stores the GitHub PAT. Pass null to clear it.
    /// In Passphrase mode, throws InvalidOperationException when locked --
    /// call <see cref="UnlockTokens"/> first.
    /// </summary>
    void SetGitHubToken(string? plainTextToken);

    /// <summary>
    /// Decrypts the stored PAT, or null when absent, locked, or undecryptable
    /// (e.g. a machine-bound blob opened on a different machine). Callers must
    /// handle null by prompting for re-entry rather than treating it as fatal.
    /// </summary>
    string? GetGitHubToken();

    /// <summary>Stores the AI review API key, DPAPI-protected, under a namespaced
    /// Extra key. Null/blank clears it. Separate from the GitHub token.</summary>
    void SetAiReviewKey(string? plainKey);

    /// <summary>The decrypted AI review key, or null if none is stored or the
    /// stored blob won't decrypt on this machine (copied settings file).</summary>
    string? GetAiReviewKey();

    /// <summary>True when a (protected) AI review key is present in settings,
    /// without decrypting it — for showing "key stored" state in the UI.</summary>
    bool HasAiReviewKey { get; }

    /// <summary>
    /// True when a stored token exists but a passphrase is needed to read it.
    /// The GitHub tab uses this to decide whether to prompt on first use.
    /// </summary>
    bool RequiresPassphrase { get; }

    /// <summary>
    /// Supplies the passphrase for Passphrase mode. Returns false on a wrong
    /// passphrase, leaving the locked state unchanged.
    /// </summary>
    bool UnlockTokens(string passphrase);

    /// <summary>
    /// Changes how the token is protected. The existing token is cleared --
    /// ciphertext is not transcoded between modes -- so the user must re-enter
    /// it afterwards. The UI should say so before calling this.
    /// </summary>
    void SetTokenProtectionMode(TokenProtectionMode mode);
}
