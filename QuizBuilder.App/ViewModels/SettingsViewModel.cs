using System.Collections.ObjectModel;
using System.IO;
using QuizBuilder.App.Services;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Models;

namespace QuizBuilder.App.ViewModels;

/// <summary>A default point value, one per question type.</summary>
/// <summary>
/// One section's "how many questions to include" row, for exact-count mode. The
/// count is stored back to settings keyed by section id, so it survives sections
/// being reordered and is ignored cleanly if a section is later deleted.
/// </summary>
public sealed class SectionCountRow : ViewModelBase
{
    private readonly Action<Guid, int> _onChanged;
    private int _count;

    public SectionCountRow(Guid sectionId, string title, int poolSize, int count, Action<Guid, int> onChanged)
    {
        SectionId = sectionId;
        Title = title;
        PoolSize = poolSize;
        _count = count;
        _onChanged = onChanged;
    }

    public Guid SectionId { get; }
    public string Title { get; }
    public int PoolSize { get; }

    public string PoolLabel => PoolSize == 1 ? "of 1 question" : $"of {PoolSize} questions";

    public int Count
    {
        get => _count;
        set
        {
            // Clamp to the section's pool: asking for more than it holds just
            // means "all", and a negative is meaningless.
            var clamped = Math.Clamp(value, 0, PoolSize);
            if (SetProperty(ref _count, clamped))
                _onChanged(SectionId, clamped);
        }
    }
}

public sealed class DefaultPointsRow : ViewModelBase
{
    private readonly Action<QuestionKind, double> _onChanged;
    private double _points;

    public DefaultPointsRow(QuestionKind kind, string label, double points,
                            Action<QuestionKind, double> onChanged)
    {
        Kind = kind;
        Label = label;
        _points = points;
        _onChanged = onChanged;
    }

    public QuestionKind Kind { get; }
    public string Label { get; }

    public double Points
    {
        get => _points;
        set
        {
            // Clamp before storing: a negative default would silently produce
            // a quiz where answering correctly loses marks.
            var clamped = Math.Clamp(value, 0, 1000);
            if (SetProperty(ref _points, clamped))
                _onChanged(Kind, clamped);
        }
    }
}

/// <summary>
/// Settings.
///
/// Every property writes straight through to AppSettings and saves. There is
/// no apply/cancel: the app is portable and single-user, so an immediate write
/// is simpler to reason about than a staged edit buffer, and it means a crash
/// never loses a preference.
/// </summary>
public sealed class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settings;
    private readonly IQuizDocumentService _document;
    private readonly IAutoSaveService _autoSave;
    private readonly IUndoService _undo;
    private readonly SpellIgnoreListStore _spellDictionary;
    private readonly DictionaryPackStore _dictionaryPacks;

    public SettingsViewModel(
        ISettingsService settings,
        IQuizDocumentService document,
        IAutoSaveService autoSave,
        IUndoService undo,
        SpellIgnoreListStore spellDictionary,
        DictionaryPackStore dictionaryPacks)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _autoSave = autoSave ?? throw new ArgumentNullException(nameof(autoSave));
        _undo = undo ?? throw new ArgumentNullException(nameof(undo));
        _spellDictionary = spellDictionary ?? throw new ArgumentNullException(nameof(spellDictionary));
        _dictionaryPacks = dictionaryPacks ?? throw new ArgumentNullException(nameof(dictionaryPacks));

        // The saved depth is only a number until it is pushed into the service
        // that enforces it.
        _undo.SetDepth(Undo.Depth);

        DefaultPoints = BuildDefaultPointsRows();
        RefreshSections();
        RefreshSpellWords();
        RefreshDictionaryPacks();

        AddSpellWordCommand = new RelayCommand(AddSpellWord, () => CanAddSpellWord);
        ImportDictionaryCommand = new RelayCommand(ImportDictionary);

        AddSymbolCommand = new RelayCommand(AddSymbol, () => CanAddSymbol);
        AddPairCommand = new RelayCommand(AddPair, () => CanAddPair);
        ResetSpecialCharactersCommand = new RelayCommand(ResetSpecialCharacters);
        RefreshEditorLists();

        ResetDefaultsCommand = new RelayCommand(ResetDefaults);
        ClearTokenCommand = new RelayCommand(
            () => { _settings.SetGitHubToken(null); Save(); OnPropertyChanged(nameof(HasStoredToken)); },
            () => HasStoredToken);
    }

    private QuizSettings Quiz => _settings.Current.Quiz;

    private AutoSaveSettings AutoSave => _settings.Current.AutoSave;
    private UndoSettings Undo => _settings.Current.Undo;

    public string SettingsFilePath => _settings.SettingsFilePath;

    public bool SettingsFileExists => File.Exists(_settings.SettingsFilePath);

    // --- Grading scope ----------------------------------------------------

    public bool GradeAllSections
    {
        get => Quiz.GradingScope == GradingScope.AllSections;
        set
        {
            if (!value) return;   // radio buttons: only react to the checked one
            Quiz.GradingScope = GradingScope.AllSections;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectSectionsAtQuizTime));
        }
    }

    public bool SelectSectionsAtQuizTime
    {
        get => Quiz.GradingScope == GradingScope.SelectAtQuizTime;
        set
        {
            if (!value) return;
            Quiz.GradingScope = GradingScope.SelectAtQuizTime;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(GradeAllSections));
        }
    }

    // --- Question selection -----------------------------------------------

    public bool UseAllQuestions
    {
        get => Quiz.SelectionMode == QuestionSelectionMode.AllQuestions;
        set
        {
            if (!value) return;
            Quiz.SelectionMode = QuestionSelectionMode.AllQuestions;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseExactCount));
            OnPropertyChanged(nameof(UseTotalCount));
            OnPropertyChanged(nameof(ShowPerSectionCounts));
            OnPropertyChanged(nameof(ShowTotalCount));
        }
    }

    public bool UseExactCount
    {
        get => Quiz.SelectionMode == QuestionSelectionMode.ExactCountPerSection;
        set
        {
            if (!value) return;
            Quiz.SelectionMode = QuestionSelectionMode.ExactCountPerSection;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseAllQuestions));
            OnPropertyChanged(nameof(UseTotalCount));
            OnPropertyChanged(nameof(ShowPerSectionCounts));
            OnPropertyChanged(nameof(ShowTotalCount));
        }
    }

    public bool UseTotalCount
    {
        get => Quiz.SelectionMode == QuestionSelectionMode.TotalCount;
        set
        {
            if (!value) return;
            Quiz.SelectionMode = QuestionSelectionMode.TotalCount;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseAllQuestions));
            OnPropertyChanged(nameof(UseExactCount));
            OnPropertyChanged(nameof(ShowPerSectionCounts));
            OnPropertyChanged(nameof(ShowTotalCount));
        }
    }

    /// <summary>
    /// The quiz-wide total for TotalCount mode. Clamped between 0 and the number
    /// of questions the quiz actually has, so it can never ask for more than
    /// exists. LostFocus binding, like the other numeric fields, so the clamp
    /// does not fight the user mid-type.
    /// </summary>
    public int TotalQuestionCount
    {
        get => Quiz.TotalQuestionCount;
        set
        {
            var clamped = Math.Clamp(value, 0, TotalAvailableQuestions);
            if (Quiz.TotalQuestionCount == clamped) return;

            Quiz.TotalQuestionCount = clamped;
            Save();

            OnPropertyChanged();
            OnPropertyChanged(nameof(TotalCountSummary));
        }
    }

    /// <summary>Every question in the quiz, the ceiling for the total-count field.</summary>
    public int TotalAvailableQuestions => _document.Current.Sections.Sum(s => s.Questions.Count);

    public string TotalCountSummary
    {
        get
        {
            var available = TotalAvailableQuestions;
            if (available == 0) return "Add questions first.";

            var n = Math.Clamp(Quiz.TotalQuestionCount, 0, available);

            if (n == 0) return "No questions will appear.";
            if (n >= available) return $"All {available} questions will appear.";

            return $"{n} of {available} questions, spread across sections by size.";
        }
    }

    public bool ShowTotalCount => UseTotalCount && _document.Current.Sections.Count > 0;

    /// <summary>
    /// The per-section count editor only makes sense in exact-count mode, and
    /// only when sections exist. Showing empty controls invites the user to
    /// configure something with no effect.
    /// </summary>
    public bool ShowPerSectionCounts => UseExactCount && _document.Current.Sections.Count > 0;

    public bool HasNoSections => _document.Current.Sections.Count == 0;

    /// <summary>Per-section count rows for exact-count mode, in display order.</summary>
    public ObservableCollection<SectionCountRow> SectionCounts { get; } = new();

    /// <summary>
    /// Rebuilds the per-section rows and re-evaluates the selection-related
    /// visibility flags. Called when the Settings tab becomes visible, so that
    /// sections added, removed, or reordered on the Quiz Builder tab are
    /// reflected without the two tabs having to stay wired together live.
    /// </summary>
    public void RefreshSections()
    {
        SectionCounts.Clear();

        foreach (var section in _document.Current.SectionsInDisplayOrder())
        {
            var pool = section.Questions.Count;

            // Default an unconfigured section to its full pool, matching the
            // compiler, which treats "no configured count" as "take all".
            var count = Quiz.QuestionCountPerSection.TryGetValue(section.Id.ToString(), out var stored)
                ? Math.Clamp(stored, 0, pool)
                : pool;

            SectionCounts.Add(new SectionCountRow(section.Id, section.Title, pool, count, OnSectionCountChanged));
        }

        OnPropertyChanged(nameof(ShowPerSectionCounts));
        OnPropertyChanged(nameof(ShowTotalCount));
        OnPropertyChanged(nameof(HasNoSections));
        OnPropertyChanged(nameof(TotalAvailableQuestions));
        OnPropertyChanged(nameof(TotalCountSummary));

        // A stored total above the current quiz size would be stale; clamp it.
        var available = TotalAvailableQuestions;
        if (Quiz.TotalQuestionCount > available)
        {
            Quiz.TotalQuestionCount = available;
            Save();
            OnPropertyChanged(nameof(TotalQuestionCount));
        }
    }

    private void OnSectionCountChanged(Guid sectionId, int count)
    {
        Quiz.QuestionCountPerSection[sectionId.ToString()] = count;
        Save();
    }

    // --- Pass mark --------------------------------------------------------

    /// <summary>
    /// Percentage of the paper's points needed to pass. Bound with LostFocus
    /// rather than PropertyChanged: the setter clamps, so typing "100" would
    /// have the intermediate "1" clamped and echoed back, making the field
    /// impossible to type into. Same trap as the section name.
    /// </summary>
    public int PassPercentage
    {
        get => Quiz.PassPercentage;
        set
        {
            var clamped = Math.Clamp(value, QuizSettings.MinPassPercentage, QuizSettings.MaxPassPercentage);
            if (Quiz.PassPercentage == clamped) return;

            Quiz.PassPercentage = clamped;
            Save();

            OnPropertyChanged();
            OnPropertyChanged(nameof(PassMarkSummary));
            OnPropertyChanged(nameof(ShowPassMarkWarning));
        }
    }

    // Two properties rather than one enum binding, because RadioButton.IsChecked
    // binds one-way-per-button. Setting either updates the model and notifies
    // both, so the pair can never disagree.
    public bool PassByQuestionCount
    {
        get => Quiz.PassMarkBasis == PassMarkBasis.QuestionCount;
        set
        {
            if (!value || PassByQuestionCount) return;

            Quiz.PassMarkBasis = PassMarkBasis.QuestionCount;
            Save();
            NotifyPassMarkChanged();
        }
    }

    public bool PassByTotalPoints
    {
        get => Quiz.PassMarkBasis == PassMarkBasis.TotalPoints;
        set
        {
            if (!value || PassByTotalPoints) return;

            Quiz.PassMarkBasis = PassMarkBasis.TotalPoints;
            Save();
            NotifyPassMarkChanged();
        }
    }

    private void NotifyPassMarkChanged()
    {
        OnPropertyChanged(nameof(PassByQuestionCount));
        OnPropertyChanged(nameof(PassByTotalPoints));
        OnPropertyChanged(nameof(PassMarkSummary));
        OnPropertyChanged(nameof(PassMarkBasisHint));
    }

    // Flash card source: three radio buttons, one bool each, same shape as the
    // pass-mark pair above. Setting one updates the model and notifies all three,
    // so exactly one reads true.
    public bool FlashFromQuiz
    {
        get => Quiz.FlashCardSource == FlashCardSource.Quiz;
        set
        {
            if (!value || FlashFromQuiz) return;

            Quiz.FlashCardSource = FlashCardSource.Quiz;
            Save();
            NotifyFlashSourceChanged();
        }
    }

    public bool FlashFromStudyCards
    {
        get => Quiz.FlashCardSource == FlashCardSource.StudyCards;
        set
        {
            if (!value || FlashFromStudyCards) return;

            Quiz.FlashCardSource = FlashCardSource.StudyCards;
            Save();
            NotifyFlashSourceChanged();
        }
    }

    public bool FlashFromBoth
    {
        get => Quiz.FlashCardSource == FlashCardSource.Both;
        set
        {
            if (!value || FlashFromBoth) return;

            Quiz.FlashCardSource = FlashCardSource.Both;
            Save();
            NotifyFlashSourceChanged();
        }
    }

    private void NotifyFlashSourceChanged()
    {
        OnPropertyChanged(nameof(FlashFromQuiz));
        OnPropertyChanged(nameof(FlashFromStudyCards));
        OnPropertyChanged(nameof(FlashFromBoth));
    }

    /// <summary>
    /// Spells out the difference, because it only shows up on a weighted paper
    /// and is easy to pick wrongly without noticing.
    /// </summary>
    public string PassMarkBasisHint => PassByQuestionCount
        ? "Every question counts equally, whatever it is worth. A question counts as correct "
          + "when it scores at least half its points."
        : "Questions worth more points count for more. A 10-point essay carries ten times the "
          + "weight of a 1-point true/false.";

    /// <summary>
    /// Restates the setting against the actual paper, so the number means
    /// something concrete rather than a bare percentage.
    /// </summary>
    public string PassMarkSummary
    {
        get
        {
            if (PassByQuestionCount)
            {
                var gradeable = _document.Current.Sections
                    .SelectMany(s => s.Questions)
                    .Count(q => q.Points > 0);

                if (gradeable == 0) return "Add some questions to see what this means.";

                var needed = (int)Math.Ceiling(gradeable * Quiz.PassPercentage / 100d);
                var label = needed == 1 ? "question" : "questions";

                return $"{needed} of {gradeable} {label} must be correct to pass.";
            }

            var total = _document.Current.TotalPoints;
            if (total <= 0) return "Add some questions to see what this means.";

            var points = Math.Ceiling(total * Quiz.PassPercentage) / 100d;
            return $"{points:0.##} of {total:0.##} points needed to pass.";
        }
    }

    public bool ShowPassMarkWarning => Quiz.PassPercentage == 0;

    // --- Randomisation ----------------------------------------------------

    public bool RandomizeQuestionOrder
    {
        get => Quiz.RandomizeQuestionOrder;
        set { Quiz.RandomizeQuestionOrder = value; Save(); OnPropertyChanged(); }
    }

    public bool RandomizeAnswerOrder
    {
        get => Quiz.RandomizeAnswerOrder;
        set { Quiz.RandomizeAnswerOrder = value; Save(); OnPropertyChanged(); }
    }

    /// <summary>
    /// When on, a question's answer explanation (if the author wrote one) is shown
    /// after the quiz is completed. Questions with no explanation show nothing.
    /// </summary>
    public bool ShowAnswerExplanations
    {
        get => Quiz.ShowAnswerExplanations;
        set { Quiz.ShowAnswerExplanations = value; Save(); OnPropertyChanged(); }
    }

    /// <summary>Study mode: a per-question "Check" button during a sitting.</summary>
    public bool InstantFeedback
    {
        get => Quiz.InstantFeedback;
        set
        {
            Quiz.InstantFeedback = value;
            Save();
            OnPropertyChanged();
            // Immediate feedback locks back-navigation; reflect that so the
            // back-nav toggle greys out and reads as inoperative.
            OnPropertyChanged(nameof(AllowBackNavigationEnabled));
        }
    }

    /// <summary>
    /// Author toggle: may the taker return to an earlier question and change its
    /// answer before submitting? On by default. Forced off in effect while
    /// immediate feedback is on. On the desktop's all-at-once take the whole
    /// paper is already on one scrollable page, so this governs the one-question
    /// -at-a-time surfaces (the mobile player); it travels as a quiz setting so
    /// author intent is explicit.
    /// </summary>
    public bool AllowBackNavigation
    {
        get => Quiz.AllowBackNavigation;
        set { Quiz.AllowBackNavigation = value; Save(); OnPropertyChanged(); }
    }

    /// <summary>Whether the back-navigation toggle is live (only when immediate
    /// feedback is off, which otherwise locks navigation).</summary>
    public bool AllowBackNavigationEnabled => !Quiz.InstantFeedback;

    // --- Timing -----------------------------------------------------------

    public bool HasTimeLimit
    {
        get => Quiz.TimeLimitMinutes.HasValue;
        set
        {
            // Default to 30 when enabling, rather than 0: a zero-minute limit
            // would end the quiz the moment it started.
            Quiz.TimeLimitMinutes = value ? Quiz.TimeLimitMinutes ?? 30 : null;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(TimeLimitMinutes));
        }
    }

    public int TimeLimitMinutes
    {
        get => Quiz.TimeLimitMinutes ?? 30;
        set
        {
            if (!HasTimeLimit) return;
            Quiz.TimeLimitMinutes = Math.Clamp(value, 1, 600);
            Save();
            OnPropertyChanged();
        }
    }

    // --- Default point values ---------------------------------------------

    public IReadOnlyList<DefaultPointsRow> DefaultPoints { get; }

    public RelayCommand ResetDefaultsCommand { get; }

    private IReadOnlyList<DefaultPointsRow> BuildDefaultPointsRows()
    {
        var labels = new (QuestionKind Kind, string Label)[]
        {
            (QuestionKind.MultipleChoiceSingle, "Multiple choice (one answer)"),
            (QuestionKind.MultipleChoiceMultiple, "Multiple choice (several answers)"),
            (QuestionKind.TrueFalse, "True / False"),
            (QuestionKind.ShortAnswer, "Short answer"),
            (QuestionKind.FillInTheBlank, "Fill in the blank"),
            (QuestionKind.Matching, "Matching"),
            (QuestionKind.Sequence, "Sequence"),
            (QuestionKind.Essay, "Essay"),
        };

        return labels
            .Select(l => new DefaultPointsRow(l.Kind, l.Label, Quiz.PointsFor(l.Kind), OnPointsChanged))
            .ToList();
    }

    private void OnPointsChanged(QuestionKind kind, double points)
    {
        Quiz.DefaultPoints[kind.ToString()] = points;
        Save();
    }

    private void ResetDefaults()
    {
        var fresh = new QuizSettings();

        foreach (var row in DefaultPoints)
            row.Points = fresh.PointsFor(row.Kind);
    }

    // --- Autosave ---------------------------------------------------------

    public bool AutoSaveEnabled
    {
        get => AutoSave.Enabled;
        set
        {
            AutoSave.Enabled = value;
            Save();

            // Apply immediately rather than at next launch: a setting that
            // needs a restart to take effect is a setting people think is
            // broken.
            _autoSave.Reconfigure();

            OnPropertyChanged();
            OnPropertyChanged(nameof(AutoSaveStatus));
        }
    }

    public int AutoSaveIntervalMinutes
    {
        get => AutoSave.IntervalMinutes;
        set
        {
            AutoSave.IntervalMinutes = Math.Clamp(
                value,
                AutoSaveSettings.MinIntervalMinutes,
                AutoSaveSettings.MaxIntervalMinutes);

            Save();
            _autoSave.Reconfigure();

            OnPropertyChanged();
            OnPropertyChanged(nameof(AutoSaveStatus));
        }
    }

    public int AutoSaveMinInterval => AutoSaveSettings.MinIntervalMinutes;
    public int AutoSaveMaxInterval => AutoSaveSettings.MaxIntervalMinutes;

    /// <summary>
    /// How many structural changes can be stepped back through. Each step is a
    /// full copy of the document, so this is a memory/safety trade rather than
    /// a free dial.
    /// </summary>
    public int UndoDepth
    {
        get => Undo.Depth;
        set
        {
            Undo.Depth = Math.Clamp(value, UndoSettings.MinDepth, UndoSettings.MaxDepth);

            Save();

            // Apply now rather than at next launch. Lowering the depth also
            // has to trim history that is already held, or the number shown
            // here would not match what the app would actually give back.
            _undo.SetDepth(Undo.Depth);

            OnPropertyChanged();
            OnPropertyChanged(nameof(UndoStatus));
        }
    }

    public int UndoMinDepth => UndoSettings.MinDepth;
    public int UndoMaxDepth => UndoSettings.MaxDepth;

    /// <summary>
    /// Spells out what the number means, including that zero is off and that
    /// typing inside an editor is not covered by it.
    /// </summary>
    public string UndoStatus =>
        UndoDepth == 0
            ? "Undo is off. Structural changes cannot be stepped back."
            : $"Steps back through the last {UndoDepth} structural change{(UndoDepth == 1 ? "" : "s")} "
              + "(adding, deleting, reordering, renaming). Typing inside a question is undone by the text box itself.";

    /// <summary>
    /// Autosave can only write to a file that already exists. Rather than let
    /// the user switch it on and quietly discover it never fired, the state is
    /// stated plainly.
    /// </summary>
    public bool SessionHasFile => !string.IsNullOrEmpty(_document.CurrentFilePath);

    public bool ShowAutoSaveCaveat => AutoSaveEnabled && !SessionHasFile;

    public string AutoSaveStatus
    {
        get
        {
            if (!AutoSaveEnabled) return "Off.";

            if (!SessionHasFile)
                return "Waiting for a saved session. Autosave starts once you save this quiz to a .qbx file.";

            return $"Saving to {Path.GetFileName(_document.CurrentFilePath)} every "
                   + $"{AutoSaveIntervalMinutes} minute{(AutoSaveIntervalMinutes == 1 ? "" : "s")}.";
        }
    }

    // --- Token protection --------------------------------------------------

    private GitHubSettings GitHub => _settings.Current.GitHub;

    public bool HasStoredToken => !string.IsNullOrEmpty(GitHub.EncryptedToken);

    public RelayCommand ClearTokenCommand { get; }

    public bool TokenMachineBound
    {
        get => GitHub.TokenProtection == TokenProtectionMode.MachineBound;
        set { if (value) SetTokenMode(TokenProtectionMode.MachineBound); }
    }

    public bool TokenPassphrase
    {
        get => GitHub.TokenProtection == TokenProtectionMode.Passphrase;
        set { if (value) SetTokenMode(TokenProtectionMode.Passphrase); }
    }

    public bool TokenNone
    {
        get => GitHub.TokenProtection == TokenProtectionMode.None;
        set { if (value) SetTokenMode(TokenProtectionMode.None); }
    }

    /// <summary>
    /// Shown next to the mode picker. Switching modes CLEARS any stored token,
    /// because ciphertext is not transcoded between modes. Saying so before the
    /// fact is the difference between a documented trade-off and silent data
    /// loss.
    /// </summary>
    public string TokenModeWarning =>
        HasStoredToken
            ? "Changing this clears your saved GitHub token. You will need to enter it again."
            : string.Empty;

    public bool ShowTokenModeWarning => HasStoredToken;

    private void SetTokenMode(TokenProtectionMode mode)
    {
        _settings.SetTokenProtectionMode(mode);
        Save();

        OnPropertyChanged(nameof(TokenMachineBound));
        OnPropertyChanged(nameof(TokenPassphrase));
        OnPropertyChanged(nameof(TokenNone));
        OnPropertyChanged(nameof(HasStoredToken));
        OnPropertyChanged(nameof(TokenModeWarning));
        OnPropertyChanged(nameof(ShowTokenModeWarning));
        RelayCommand.RaiseCanExecuteChanged();
    }

    // ----- AI grammar review (opt-in; Phase 1 = settings + key only) -------- //

    private AiReviewSettings Ai => _settings.Current.AiReview;

    /// <summary>The provider options in UI order: Off, Local endpoint (privacy-
    /// first), then Claude. Bound to the dropdown.</summary>
    public IReadOnlyList<AiProviderOption> AiProviderOptions { get; } = new[]
    {
        new AiProviderOption(AiProvider.Off, "Off — no AI review (default)"),
        new AiProviderOption(AiProvider.LocalEndpoint, "Local endpoint (stays on your machine/network)"),
        new AiProviderOption(AiProvider.Claude, "Claude (sends text to Anthropic)"),
        new AiProviderOption(AiProvider.GrammarBot, "GrammarBot (sends text to grammarbot.io)"),
        new AiProviderOption(AiProvider.Custom, "Custom endpoint (OpenAI-style, your own URL + key)"),
    };

    public AiProviderOption SelectedAiProvider
    {
        get => AiProviderOptions.First(o => o.Provider == Ai.Provider);
        set
        {
            if (value is null || value.Provider == Ai.Provider) return;
            Ai.Provider = value.Provider;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLocalEndpointSelected));
            OnPropertyChanged(nameof(IsClaudeSelected));
            OnPropertyChanged(nameof(IsCustomSelected));
            OnPropertyChanged(nameof(ShowsCloudNotice));
            OnPropertyChanged(nameof(NeedsApiKey));
            OnPropertyChanged(nameof(UsesModel));
            OnPropertyChanged(nameof(CloudNoticeText));
        }
    }

    public bool IsLocalEndpointSelected => Ai.Provider == AiProvider.LocalEndpoint;
    public bool IsClaudeSelected => Ai.Provider == AiProvider.Claude;

    /// <summary>The custom endpoint needs its own URL field shown.</summary>
    public bool IsCustomSelected => Ai.Provider == AiProvider.Custom;

    /// <summary>Shown when the selected provider sends content off-device, so the
    /// privacy implication is never hidden. True for every cloud provider.</summary>
    public bool ShowsCloudNotice =>
        Ai.Provider is AiProvider.Claude or AiProvider.GrammarBot or AiProvider.Custom;

    /// <summary>The cloud providers need a key; a local endpoint usually doesn't.</summary>
    public bool NeedsApiKey =>
        Ai.Provider is AiProvider.Claude or AiProvider.GrammarBot or AiProvider.Custom;

    /// <summary>Whether a model name is used (every OpenAI-style provider; not
    /// GrammarBot, which has no model selection).</summary>
    public bool UsesModel =>
        Ai.Provider is AiProvider.LocalEndpoint or AiProvider.Claude or AiProvider.Custom;

    /// <summary>Provider-specific wording for the "sends your text" notice, so it
    /// names the actual destination instead of always saying Claude/Anthropic.</summary>
    public string CloudNoticeText => Ai.Provider switch
    {
        AiProvider.Claude =>
            "With Claude selected, the text you choose to check is sent to Anthropic's servers when you run a check. Nothing is sent until you explicitly run an AI check.",
        AiProvider.GrammarBot =>
            "With GrammarBot selected, the text you choose to check is sent to grammarbot.io when you run a check. Nothing is sent until you explicitly run an AI check.",
        AiProvider.Custom =>
            "With a custom endpoint, the text you choose to check is sent to the URL you set below when you run a check. Nothing is sent until you explicitly run an AI check.",
        _ => string.Empty,
    };

    public string? AiLocalEndpointUrl
    {
        get => Ai.LocalEndpointUrl;
        set
        {
            if (Ai.LocalEndpointUrl == value) return;
            Ai.LocalEndpointUrl = value;
            Save();
            OnPropertyChanged();
        }
    }

    public string? AiCustomEndpointUrl
    {
        get => Ai.CustomEndpointUrl;
        set
        {
            if (Ai.CustomEndpointUrl == value) return;
            Ai.CustomEndpointUrl = value;
            Save();
            OnPropertyChanged();
        }
    }

    public string? AiModel
    {
        get => Ai.Model;
        set
        {
            if (Ai.Model == value) return;
            Ai.Model = value;
            Save();
            OnPropertyChanged();
        }
    }

    public bool HasAiKey => _settings.HasAiReviewKey;

    /// <summary>
    /// Sets (and encrypts) the AI key from the password box. Not a bound
    /// property — the plaintext key is passed in at the call site and never held
    /// in a VM field, mirroring how the GitHub token is handled.
    /// </summary>
    public void SetAiKey(string? plainKey)
    {
        _settings.SetAiReviewKey(plainKey);
        Save();
        OnPropertyChanged(nameof(HasAiKey));
    }

    public RelayCommand ClearAiKeyCommand => _clearAiKeyCommand ??= new RelayCommand(
        () => { _settings.SetAiReviewKey(null); Save(); OnPropertyChanged(nameof(HasAiKey)); },
        () => HasAiKey);
    private RelayCommand? _clearAiKeyCommand;

    private void Save()
    {
        _settings.Save();
        OnPropertyChanged(nameof(SettingsFileExists));
    }

    // ----- Spelling dictionary (custom words the checker treats as correct) -- //

    /// <summary>The words the user has added to their custom spelling dictionary,
    /// shown in Settings so they can be reviewed and removed. Each row wraps one
    /// word plus a remove command.</summary>
    public ObservableCollection<SpellWordRow> SpellWords { get; } = new();

    public bool HasSpellWords => SpellWords.Count > 0;

    public bool HasNoSpellWords => SpellWords.Count == 0;

    private string _newSpellWord = string.Empty;
    public string NewSpellWord
    {
        get => _newSpellWord;
        set
        {
            if (SetProperty(ref _newSpellWord, value))
            {
                OnPropertyChanged(nameof(CanAddSpellWord));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanAddSpellWord => !string.IsNullOrWhiteSpace(NewSpellWord);

    public RelayCommand AddSpellWordCommand { get; }

    private void AddSpellWord()
    {
        if (_spellDictionary.Add(NewSpellWord))
        {
            NewSpellWord = string.Empty;
            RefreshSpellWords();
        }
        else
        {
            // Already present (or blank): just clear the box so it's clear the
            // word is known, without a duplicate row.
            NewSpellWord = string.Empty;
        }
    }

    private void RemoveSpellWord(string word)
    {
        if (_spellDictionary.Remove(word))
            RefreshSpellWords();
    }

    public void RefreshSpellWords()
    {
        SpellWords.Clear();
        foreach (var word in _spellDictionary.GetWords()
                     .OrderBy(w => w, StringComparer.CurrentCultureIgnoreCase))
        {
            SpellWords.Add(new SpellWordRow(word, new RelayCommand(() => RemoveSpellWord(word))));
        }
        OnPropertyChanged(nameof(HasSpellWords));
        OnPropertyChanged(nameof(HasNoSpellWords));
    }

    // ----- Dictionary packs (add-on domain dictionaries) ------------------ //

    /// <summary>
    /// Available add-on dictionary packs (Legal &amp; Real Estate, Math, …,
    /// plus any imported), each a row with an enable toggle. Turning one on adds
    /// its words to the offline spell-checker so domain terms stop being flagged.
    /// </summary>
    public ObservableCollection<DictionaryPackRow> DictionaryPacks { get; } = new();

    public bool HasDictionaryPacks => DictionaryPacks.Count > 0;

    /// <summary>Raised when the user asks to import a .txt dictionary; the view
    /// opens a file dialog (a view concern) and calls <see cref="ImportDictionaryFile"/>.</summary>
    public event EventHandler? DictionaryImportRequested;

    public RelayCommand ImportDictionaryCommand { get; private set; } = null!;

    private void ImportDictionary() => DictionaryImportRequested?.Invoke(this, EventArgs.Empty);

    private string _dictionaryImportError = string.Empty;
    /// <summary>Last import error, shown under the Import button; empty when none.</summary>
    public string DictionaryImportError
    {
        get => _dictionaryImportError;
        private set { SetProperty(ref _dictionaryImportError, value); OnPropertyChanged(nameof(HasDictionaryImportError)); }
    }
    public bool HasDictionaryImportError => !string.IsNullOrEmpty(DictionaryImportError);

    /// <summary>Called by the view once the user has chosen a .txt file.</summary>
    public void ImportDictionaryFile(string path)
    {
        try
        {
            _dictionaryPacks.Import(path);
            DictionaryImportError = string.Empty;
            RefreshDictionaryPacks();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DictionaryImportError = $"Couldn't import that dictionary: {ex.Message}";
        }
    }

    private void SetPackEnabled(string packId, bool enabled)
    {
        _dictionaryPacks.SetEnabled(packId, enabled);
    }

    private void RemovePack(string packId)
    {
        _dictionaryPacks.RemoveImported(packId);
        RefreshDictionaryPacks();
    }

    public void RefreshDictionaryPacks()
    {
        DictionaryPacks.Clear();
        foreach (var pack in _dictionaryPacks.AllPacks()
                     .OrderByDescending(p => p.IsBuiltIn)
                     .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            DictionaryPacks.Add(new DictionaryPackRow(
                pack,
                isEnabled: _dictionaryPacks.IsEnabled(pack.Id),
                onToggle: SetPackEnabled,
                onRemove: pack.IsBuiltIn ? null : new RelayCommand(() => RemovePack(pack.Id))));
        }
        OnPropertyChanged(nameof(HasDictionaryPacks));
    }

    // ----- Editor: special characters & auto-replace ---------------------- //

    private EditorSettings Editor => _settings.Current.Editor;

    /// <summary>Master toggle for type-as-you-go auto-replace ("(R)"->"®").</summary>
    public bool AutoReplaceEnabled
    {
        get => Editor.AutoReplaceEnabled;
        set
        {
            if (Editor.AutoReplaceEnabled == value) return;
            Editor.AutoReplaceEnabled = value;
            OnPropertyChanged();
            Save();
        }
    }

    /// <summary>The palette symbols (defaults + custom), each with a remove command.</summary>
    public ObservableCollection<SymbolRow> PaletteSymbols { get; } = new();

    private string _newSymbol = string.Empty;
    public string NewSymbol
    {
        get => _newSymbol;
        set
        {
            if (SetProperty(ref _newSymbol, value))
            {
                OnPropertyChanged(nameof(CanAddSymbol));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanAddSymbol => !string.IsNullOrWhiteSpace(NewSymbol);
    public RelayCommand AddSymbolCommand { get; private set; } = null!;

    private void AddSymbol()
    {
        var symbol = NewSymbol.Trim();
        NewSymbol = string.Empty;
        if (symbol.Length == 0) return;

        // Re-adding a removed default un-removes it; a genuinely new symbol is
        // appended to the custom list. Either way it reappears in the palette.
        if (EditorDefaults.Symbols.Contains(symbol))
            Editor.RemovedDefaultSymbols.Remove(symbol);
        else if (!Editor.CustomSymbols.Contains(symbol))
            Editor.CustomSymbols.Add(symbol);

        Save();
        RefreshEditorLists();
    }

    private void RemoveSymbol(string symbol)
    {
        // A custom symbol is dropped; a default is recorded as removed so the
        // removal sticks without hard-coding the default list in settings.
        if (Editor.CustomSymbols.Remove(symbol))
        {
            // was custom
        }
        else if (EditorDefaults.Symbols.Contains(symbol)
                 && !Editor.RemovedDefaultSymbols.Contains(symbol))
        {
            Editor.RemovedDefaultSymbols.Add(symbol);
        }

        Save();
        RefreshEditorLists();
    }

    /// <summary>The active shortcut -> symbol pairs, each with a remove command.</summary>
    public ObservableCollection<AutoReplaceRow> AutoReplacePairs { get; } = new();

    private string _newShortcut = string.Empty;
    public string NewShortcut
    {
        get => _newShortcut;
        set
        {
            if (SetProperty(ref _newShortcut, value))
            {
                OnPropertyChanged(nameof(CanAddPair));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private string _newShortcutSymbol = string.Empty;
    public string NewShortcutSymbol
    {
        get => _newShortcutSymbol;
        set
        {
            if (SetProperty(ref _newShortcutSymbol, value))
            {
                OnPropertyChanged(nameof(CanAddPair));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanAddPair =>
        !string.IsNullOrWhiteSpace(NewShortcut) && !string.IsNullOrEmpty(NewShortcutSymbol);

    public RelayCommand AddPairCommand { get; private set; } = null!;

    private void AddPair()
    {
        var shortcut = NewShortcut.Trim();
        var symbol = NewShortcutSymbol;
        NewShortcut = string.Empty;
        NewShortcutSymbol = string.Empty;
        if (shortcut.Length == 0 || symbol.Length == 0) return;

        // A custom pair overrides a default of the same shortcut, and un-disables
        // it if it had been disabled.
        Editor.DisabledDefaultShortcuts.Remove(shortcut);
        Editor.CustomAutoReplace[shortcut] = symbol;

        Save();
        RefreshEditorLists();
    }

    private void RemovePair(string shortcut)
    {
        if (Editor.CustomAutoReplace.Remove(shortcut))
        {
            // was custom (or a custom override of a default); if a default of the
            // same shortcut still exists, also disable it so removal is complete.
            if (EditorDefaults.AutoReplace.Any(p => p.Key == shortcut)
                && !Editor.DisabledDefaultShortcuts.Contains(shortcut))
                Editor.DisabledDefaultShortcuts.Add(shortcut);
        }
        else if (EditorDefaults.AutoReplace.Any(p => p.Key == shortcut)
                 && !Editor.DisabledDefaultShortcuts.Contains(shortcut))
        {
            Editor.DisabledDefaultShortcuts.Add(shortcut);
        }

        Save();
        RefreshEditorLists();
    }

    /// <summary>
    /// Restores the built-in palette and auto-replace shortcuts, undoing every
    /// customisation. Because settings store only deltas against
    /// <see cref="EditorDefaults"/>, clearing the four delta lists is all it takes
    /// for <c>EffectiveSymbols()</c>/<c>EffectiveAutoReplace()</c> to return the
    /// pristine defaults — including any defaults added in a later build. The
    /// master auto-replace toggle is left as the user set it.
    /// </summary>
    public RelayCommand ResetSpecialCharactersCommand { get; private set; } = null!;

    private void ResetSpecialCharacters()
    {
        Editor.CustomSymbols.Clear();
        Editor.RemovedDefaultSymbols.Clear();
        Editor.CustomAutoReplace.Clear();
        Editor.DisabledDefaultShortcuts.Clear();

        Save();
        RefreshEditorLists();
    }

    public void RefreshEditorLists()
    {
        PaletteSymbols.Clear();
        foreach (var s in Editor.EffectiveSymbols())
            PaletteSymbols.Add(new SymbolRow(s, new RelayCommand(() => RemoveSymbol(s))));

        AutoReplacePairs.Clear();
        foreach (var (shortcut, symbol) in Editor.EffectiveAutoReplace()
                     .OrderBy(p => p.Key, StringComparer.Ordinal))
            AutoReplacePairs.Add(new AutoReplaceRow(shortcut, symbol,
                new RelayCommand(() => RemovePair(shortcut))));

        OnPropertyChanged(nameof(AutoReplaceEnabled));
    }
}

/// <summary>One palette symbol, with a command to remove it from the palette.</summary>
public sealed class SymbolRow
{
    public SymbolRow(string symbol, RelayCommand removeCommand)
    {
        Symbol = symbol;
        RemoveCommand = removeCommand;
    }

    public string Symbol { get; }
    public RelayCommand RemoveCommand { get; }
}

/// <summary>One shortcut -> symbol auto-replace pair, with a remove command.</summary>
public sealed class AutoReplaceRow
{
    public AutoReplaceRow(string shortcut, string symbol, RelayCommand removeCommand)
    {
        Shortcut = shortcut;
        Symbol = symbol;
        RemoveCommand = removeCommand;
    }

    public string Shortcut { get; }
    public string Symbol { get; }
    public string Display => $"{Shortcut}  →  {Symbol}";
    public RelayCommand RemoveCommand { get; }
}

/// <summary>One word in the custom spelling dictionary, with a command to remove it.</summary>
public sealed class SpellWordRow
{
    public SpellWordRow(string word, RelayCommand removeCommand)
    {
        Word = word;
        RemoveCommand = removeCommand;
    }

    public string Word { get; }
    public RelayCommand RemoveCommand { get; }
}

/// <summary>One add-on dictionary pack as a settings row: name, word count, an
/// enable toggle, and (for imported packs) a remove command.</summary>
public sealed class DictionaryPackRow : ViewModelBase
{
    private readonly Action<string, bool> _onToggle;
    private bool _isEnabled;

    public DictionaryPackRow(
        QuizBuilder.Core.Services.WordListPack pack,
        bool isEnabled,
        Action<string, bool> onToggle,
        RelayCommand? onRemove)
    {
        Id = pack.Id;
        Name = pack.Name;
        WordCount = pack.WordCount;
        IsBuiltIn = pack.IsBuiltIn;
        _isEnabled = isEnabled;
        _onToggle = onToggle;
        RemoveCommand = onRemove;
    }

    public string Id { get; }
    public string Name { get; }
    public int WordCount { get; }
    public bool IsBuiltIn { get; }

    /// <summary>A short "164 words" / "built-in" descriptor for the row.</summary>
    public string Detail => IsBuiltIn ? $"Built-in · {WordCount} words" : $"Imported · {WordCount} words";

    /// <summary>Null for built-in packs (they can't be removed, only disabled).</summary>
    public RelayCommand? RemoveCommand { get; }

    public bool CanRemove => RemoveCommand is not null;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (SetProperty(ref _isEnabled, value))
                _onToggle(Id, value);
        }
    }
}

/// <summary>A selectable AI provider with a human-readable label for the dropdown.</summary>
public sealed class AiProviderOption
{
    public AiProviderOption(AiProvider provider, string label)
    {
        Provider = provider;
        Label = label;
    }

    public AiProvider Provider { get; }
    public string Label { get; }
}
