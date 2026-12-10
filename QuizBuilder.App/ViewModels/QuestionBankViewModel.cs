using System.Collections.ObjectModel;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Models;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.ViewModels;

/// <summary>One bank entry, as a row: a preview of the question, its tags
/// (edited as a comma-separated list) and its difficulty.</summary>
public sealed class BankEntryRowViewModel : ViewModelBase
{
    private readonly Action<Guid, IEnumerable<string?>?> _setTags;
    private readonly Action<Guid, BankDifficulty> _setDifficulty;
    private string _tagsText;
    private BankDifficulty _difficulty;

    public BankEntryRowViewModel(
        BankEntry entry,
        Action<Guid, IEnumerable<string?>?> setTags,
        Action<Guid, BankDifficulty> setDifficulty,
        Func<Guid, byte[]?> loadImage,
        Action<Guid> attachImage,
        Action<Guid> clearImage,
        Action<Guid> remove,
        Action<Guid> addToQuiz)
    {
        Entry = entry;
        _setTags = setTags;
        _setDifficulty = setDifficulty;
        _loadImage = loadImage;
        _tagsText = string.Join(", ", entry.Tags);
        _difficulty = entry.Difficulty;

        TypeLabel = entry.Question.KindDisplayName;
        Prompt = string.IsNullOrWhiteSpace(entry.Question.Prompt)
            ? "(no prompt)"
            : entry.Question.Prompt;

        HasImage = !string.IsNullOrEmpty(entry.ImageRelativePath);

        RemoveCommand = new RelayCommand(() => remove(entry.Id));
        AddToQuizCommand = new RelayCommand(() => addToQuiz(entry.Id));
        AttachImageCommand = new RelayCommand(() => attachImage(entry.Id));
        ClearImageCommand = new RelayCommand(() => clearImage(entry.Id));
    }

    private readonly Func<Guid, byte[]?> _loadImage;

    public BankEntry Entry { get; }
    public string Prompt { get; }
    public string TypeLabel { get; }

    /// <summary>Whether this entry has an image attached.</summary>
    public bool HasImage { get; }

    /// <summary>Label on the attach button: add vs replace.</summary>
    public string AttachImageLabel => HasImage ? "Replace image" : "Add image";

    /// <summary>
    /// The image bytes for a thumbnail, loaded lazily from the sidecar on first
    /// access so building a long list of rows doesn't read every file up front.
    /// Null when there's no image. The view binds this to an Image source via a
    /// bytes→BitmapImage converter.
    /// </summary>
    private byte[]? _imageBytes;
    private bool _imageLoaded;

    /// <summary>
    /// Thumbnail bytes, read from the sidecar once and cached. The view binds
    /// this for a BitmapImage; without the cache a long image-heavy bank re-reads
    /// every file from disk on each binding evaluation (scrolling, redraws). A
    /// row is rebuilt whenever its entry changes, so the cache can't go stale.
    /// </summary>
    public byte[]? ImageBytes
    {
        get
        {
            if (!_imageLoaded)
            {
                _imageBytes = HasImage ? _loadImage(Entry.Id) : null;
                _imageLoaded = true;
            }
            return _imageBytes;
        }
    }

    public RelayCommand RemoveCommand { get; }
    public RelayCommand AddToQuizCommand { get; }
    public RelayCommand AttachImageCommand { get; }
    public RelayCommand ClearImageCommand { get; }

    /// <summary>The difficulty choices shown in the row dropdown.</summary>
    public IReadOnlyList<BankDifficulty> DifficultyChoices { get; } = new[]
    {
        BankDifficulty.Unspecified, BankDifficulty.Easy,
        BankDifficulty.Medium, BankDifficulty.Hard,
    };

    /// <summary>
    /// Editable tags as a comma-separated string; split and committed to the
    /// store on change. Normalisation (trim/de-dupe) happens in the service, so
    /// what the store keeps is clean even if the text is messy.
    /// </summary>
    public string TagsText
    {
        get => _tagsText;
        set
        {
            if (_tagsText == value) return;

            _tagsText = value;
            OnPropertyChanged();
            _setTags(Entry.Id, SplitTags(value));
        }
    }

    public BankDifficulty Difficulty
    {
        get => _difficulty;
        set
        {
            if (_difficulty == value) return;

            _difficulty = value;
            OnPropertyChanged();
            _setDifficulty(Entry.Id, value);
        }
    }

    private static IEnumerable<string?> SplitTags(string? text) =>
        (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>
/// The Question Bank tab: a reusable pool of questions. Authors save questions
/// here from the builder, organise them with a category, filter by it, and add
/// a copy into the current quiz's chosen section.
/// </summary>
public sealed class QuestionBankViewModel : ViewModelBase
{
    private readonly IQuestionBankService _bank;
    private readonly IQuizDocumentService _document;
    private readonly IQuizPackageService _package;
    private readonly IUndoService _undo;

    private bool _isVisible;
    private bool _isStale = true;
    private string _tagFilter = AllTags;
    private BankDifficulty _difficultyFilter = BankDifficulty.Unspecified;
    private SectionTargetViewModel? _targetSection;

    private const string AllTags = "All tags";

    public QuestionBankViewModel(
        IQuestionBankService bank,
        IQuizDocumentService document,
        IQuizPackageService package,
        IUndoService undo)
    {
        _bank = bank ?? throw new ArgumentNullException(nameof(bank));
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _package = package ?? throw new ArgumentNullException(nameof(package));
        _undo = undo ?? throw new ArgumentNullException(nameof(undo));

        Entries = new ObservableCollection<BankEntryRowViewModel>();
        TagFilters = new ObservableCollection<string> { AllTags };
        DifficultyFilters = new ObservableCollection<BankDifficulty>
        {
            BankDifficulty.Unspecified, BankDifficulty.Easy,
            BankDifficulty.Medium, BankDifficulty.Hard,
        };
        TargetSections = new ObservableCollection<SectionTargetViewModel>();

        _bank.BankChanged += (_, _) => MarkStale();
        _document.DocumentChanged += (_, _) => MarkStale();
    }

    public ObservableCollection<BankEntryRowViewModel> Entries { get; }
    public ObservableCollection<string> TagFilters { get; }

    /// <summary>Difficulty filter choices; Unspecified reads as "Any difficulty".</summary>
    public ObservableCollection<BankDifficulty> DifficultyFilters { get; }
    public ObservableCollection<SectionTargetViewModel> TargetSections { get; }

    public bool IsEmpty => Entries.Count == 0;

    /// <summary>Whether there is a section to add a question into.</summary>
    public bool CanAddToQuiz => TargetSections.Count > 0;

    public string EmptyMessage =>
        _bank.All().Count == 0
            ? "No saved questions yet. In the Quiz Builder, use \"Save to bank\" on a question to add it here."
            : "No questions match these filters.";

    public string TagFilter
    {
        get => _tagFilter;
        set
        {
            if (_tagFilter == value) return;

            _tagFilter = value;
            OnPropertyChanged();
            RebuildEntries();
        }
    }

    public BankDifficulty DifficultyFilter
    {
        get => _difficultyFilter;
        set
        {
            if (_difficultyFilter == value) return;

            _difficultyFilter = value;
            OnPropertyChanged();
            RebuildEntries();
        }
    }

    /// <summary>The section a pulled question is added to.</summary>
    public SectionTargetViewModel? TargetSection
    {
        get => _targetSection;
        set
        {
            if (ReferenceEquals(_targetSection, value)) return;

            _targetSection = value;
            OnPropertyChanged();
        }
    }

    public void OnActivated()
    {
        _isVisible = true;
        if (_isStale) Refresh();
    }

    public void OnDeactivated() => _isVisible = false;

    private void MarkStale()
    {
        _isStale = true;
        if (_isVisible) Refresh();
    }

    public void Refresh()
    {
        _isStale = false;

        RebuildTagFilters();
        RebuildTargetSections();
        RebuildEntries();
    }

    private void RebuildTagFilters()
    {
        var selected = _tagFilter;

        TagFilters.Clear();
        TagFilters.Add(AllTags);
        foreach (var tag in _bank.Tags())
            TagFilters.Add(tag);

        // Keep the current selection if it still exists, else fall back to All.
        _tagFilter = TagFilters.Contains(selected) ? selected : AllTags;
        OnPropertyChanged(nameof(TagFilter));
    }

    private void RebuildTargetSections()
    {
        var previousId = _targetSection?.SectionId;

        TargetSections.Clear();
        foreach (var section in _document.Current.SectionsInDisplayOrder())
            TargetSections.Add(new SectionTargetViewModel(section.Id, section.Title));

        _targetSection = TargetSections.FirstOrDefault(s => s.SectionId == previousId)
                         ?? TargetSections.FirstOrDefault();

        OnPropertyChanged(nameof(TargetSection));
        OnPropertyChanged(nameof(CanAddToQuiz));
    }

    private void RebuildEntries()
    {
        Entries.Clear();

        var tagFilter = _tagFilter == AllTags ? null : _tagFilter;

        var entries = _bank.All()
            .Where(e => BankTagging.MatchesFilter(e.Tags, e.Difficulty, tagFilter, _difficultyFilter));

        foreach (var entry in entries)
            Entries.Add(new BankEntryRowViewModel(
                entry, _bank.SetTags, _bank.SetDifficulty,
                LoadEntryImage, RequestAttachImage, ClearEntryImage,
                RemoveEntry, AddEntryToQuiz));

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private void RemoveEntry(Guid entryId) => _bank.Remove(entryId);

    /// <summary>Thumbnail bytes for a row, read from the sidecar by entry id.</summary>
    private byte[]? LoadEntryImage(Guid entryId)
    {
        var entry = _bank.All().FirstOrDefault(e => e.Id == entryId);
        return entry is null ? null : _bank.GetImage(entry.ImageRelativePath);
    }

    /// <summary>
    /// Raised when a row's Add/Replace-image button is pressed. The view handles
    /// it (opens a file dialog, reads the bytes) and calls back into
    /// <see cref="AttachImage"/> — the OpenFileDialog is a view concern, exactly
    /// as on the editor's "Add image to question".
    /// </summary>
    public event EventHandler<Guid>? ImageAttachRequested;

    private void RequestAttachImage(Guid entryId) =>
        ImageAttachRequested?.Invoke(this, entryId);

    /// <summary>Called by the view once the user has chosen an image file.</summary>
    public void AttachImage(Guid entryId, byte[] bytes, string originalFileName)
    {
        _bank.SetImage(entryId, bytes, originalFileName);
    }

    private void ClearEntryImage(Guid entryId) => _bank.ClearImage(entryId);

    private void AddEntryToQuiz(Guid entryId)
    {
        if (_targetSection is null) return;

        var entry = _bank.All().FirstOrDefault(e => e.Id == entryId);
        if (entry is null) return;

        // Clone so the quiz gets its own copy: editing it in the quiz must not
        // reach the bank, and adding the same bank question to two quizzes must
        // give each an independent question. Clone() also mints a fresh id.
        var question = entry.Question.Clone();

        // Bridge the two image stores: a bank entry's image lives in the bank
        // sidecar; a quiz question's image lives in the .qbx package. Copy the
        // bytes into the package and repoint the cloned question at the package
        // path so the pulled question carries its picture. Both stores are
        // content-addressed, so AddImage reuses an existing package entry if the
        // same image is already there. If the sidecar bytes are gone, the
        // question simply arrives image-free rather than failing the pull.
        var bankImage = entry.ImageRelativePath;
        if (!string.IsNullOrEmpty(bankImage))
        {
            var bytes = _bank.GetImage(bankImage);
            question.ImageRelativePath = bytes is { Length: > 0 }
                ? _package.AddImage(bytes, bankImage)
                : null;
        }

        _undo.CaptureBeforeChange("Add question from bank");
        _document.AddQuestion(_targetSection.SectionId, question);
    }
}

/// <summary>A section the author can add a pulled question into.</summary>
public sealed class SectionTargetViewModel
{
    public SectionTargetViewModel(Guid sectionId, string title)
    {
        SectionId = sectionId;
        Title = string.IsNullOrWhiteSpace(title) ? "(untitled section)" : title;
    }

    public Guid SectionId { get; }
    public string Title { get; }
}
