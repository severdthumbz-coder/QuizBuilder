using System.Collections.Generic;
using System.Globalization;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Models;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.ViewModels;

/// <summary>
/// The Review tab: spaced-repetition study over the quiz's flash cards. A thin
/// WPF wrapper over <see cref="ReviewSession"/> — the scheduling and due-queue
/// logic live in Core (tested on Linux); this layer holds the "which card am I
/// looking at, is it flipped" view state and forwards grades.
///
/// Flow: the session hands us the cards due today. We show one front, the user
/// reveals the back, then grades it (Again/Hard/Good/Easy). Grading advances the
/// card's schedule via Core and moves to the next due card. When the queue is
/// empty we show a "done for today" state.
/// </summary>
/// <summary>
/// One square in the review-calendar heatmap. A blank is a lead-in pad so the
/// first of the month lands under the right weekday; a day square carries an
/// opacity (0 = no activity, stronger with more) and whether it is today or part
/// of the current streak, which the view turns into shading and an accent ring.
/// </summary>
public sealed class CalendarItemViewModel
{
    private CalendarItemViewModel() { }

    public bool IsBlank { get; private init; }
    public string DayNumber { get; private init; } = string.Empty;

    /// <summary>0.0 (no activity) .. 1.0 (busiest), for the fill opacity.</summary>
    public double FillOpacity { get; private init; }

    public bool InStreak { get; private init; }
    public bool IsToday { get; private init; }
    public string Tooltip { get; private init; } = string.Empty;

    public static CalendarItemViewModel Blank() => new() { IsBlank = true };

    public static CalendarItemViewModel ForCell(CalendarCell cell, bool isToday)
    {
        // Three intensity steps is plenty for a month of study: none, some, lots.
        var opacity = cell.Count switch
        {
            0 => 0.0,
            1 => 0.45,
            2 => 0.7,
            _ => 1.0,
        };

        var tip = cell.Count == 0
            ? cell.Day.ToString("MMM d")
            : $"{cell.Day:MMM d}: {cell.Count} " + (cell.Count == 1 ? "activity" : "activities");

        return new CalendarItemViewModel
        {
            IsBlank = false,
            DayNumber = cell.Day.Day.ToString(CultureInfo.CurrentCulture),
            FillOpacity = opacity,
            InStreak = cell.InCurrentStreak,
            IsToday = isToday,
            Tooltip = tip,
        };
    }
}

public sealed class ReviewViewModel : ViewModelBase
{
    private readonly IQuizDocumentService _document;
    private readonly IReviewProgressStore _store;
    private readonly IQuizPackageService _images;
    private readonly IStudyActivityStore _activity;
    private readonly IAttemptHistoryService _history;

    private List<StudyCard> _due = new();
    private int _index;
    private bool _showingBack;
    private bool _isVisible;
    private bool _isStale = true;

    public ReviewViewModel(
        IQuizDocumentService document,
        IReviewProgressStore store,
        IQuizPackageService images,
        IStudyActivityStore activity,
        IAttemptHistoryService history)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _images = images ?? throw new ArgumentNullException(nameof(images));
        _activity = activity ?? throw new ArgumentNullException(nameof(activity));
        _history = history ?? throw new ArgumentNullException(nameof(history));

        // Cards added/edited or progress reset elsewhere both change what's due.
        _document.DocumentChanged += (_, _) => MarkStale();
        _store.ProgressChanged += (_, _) => MarkStale();

        // A quiz sitting elsewhere, or another review, changes the streak.
        _activity.ActivityChanged += (_, _) => MarkStale();
        _history.HistoryChanged += (_, _) => MarkStale();

        RevealCommand = new RelayCommand(Reveal, () => HasCard && !_showingBack);
        AgainCommand = new RelayCommand(() => Grade(ReviewGrade.Again), () => CanGrade);
        HardCommand = new RelayCommand(() => Grade(ReviewGrade.Hard), () => CanGrade);
        GoodCommand = new RelayCommand(() => Grade(ReviewGrade.Good), () => CanGrade);
        EasyCommand = new RelayCommand(() => Grade(ReviewGrade.Easy), () => CanGrade);
        RestartCommand = new RelayCommand(Rebuild, () => !_isVisible || _isStale || IsDone);
    }

    public RelayCommand RevealCommand { get; }
    public RelayCommand AgainCommand { get; }
    public RelayCommand HardCommand { get; }
    public RelayCommand GoodCommand { get; }
    public RelayCommand EasyCommand { get; }
    public RelayCommand RestartCommand { get; }

    /// <summary>Called by the shell when this tab becomes visible.</summary>
    public void OnActivated()
    {
        _isVisible = true;
        if (_isStale) Rebuild();
    }

    public void OnDeactivated() => _isVisible = false;

    private void MarkStale()
    {
        _isStale = true;
        if (_isVisible) Rebuild();
    }

    private void Rebuild()
    {
        _hasAnyStudyCards = _document.Current.StudyCards.Count > 0;
        var session = new ReviewSession(_store, _document.Current);
        _due = new List<StudyCard>(session.DueCards());
        _index = 0;
        _showingBack = false;
        _isStale = false;
        RefreshStreak();
        RaiseAll();
    }

    private bool _hasAnyStudyCards;

    // ----- Study streak + review calendar --------------------------------- //

    private StreakSummary _streak = StreakSummary.Empty;
    private IReadOnlyList<CalendarCell> _calendar = Array.Empty<CalendarCell>();

    /// <summary>
    /// All local study days across everything: every quiz attempt (bucketed to
    /// its local date) plus every recorded review day. Streaks are global — a
    /// day you studied in any form keeps the streak alive — so attempts from all
    /// quizzes are unioned, not just the open one's.
    /// </summary>
    private List<DateOnly> CollectActivityDays()
    {
        var days = new List<DateOnly>();

        // Review days are already local dates.
        days.AddRange(_activity.AllDays());

        // Attempt days: bucket each sitting's timestamp to the local calendar day.
        foreach (var record in _history.AllAttempts())
            days.Add(DateOnly.FromDateTime(record.TakenAt.ToLocalTime().DateTime));

        return days;
    }

    private void RefreshStreak()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = CollectActivityDays();

        _streak = StudyStreakService.Summarize(days, today);
        var cells = StudyStreakService.MonthCells(days, today.Year, today.Month, today);

        // Lead-in blanks so day 1 sits under the right weekday column (Sun..Sat).
        CalendarItems = BuildCalendarItems(cells, today);

        CalendarMonthLabel = new DateTime(today.Year, today.Month, 1)
            .ToString("MMMM yyyy", CultureInfo.CurrentCulture);

        OnPropertyChanged(nameof(CurrentStreakText));
        OnPropertyChanged(nameof(LongestStreakText));
        OnPropertyChanged(nameof(HasStreak));
        OnPropertyChanged(nameof(CalendarItems));
        OnPropertyChanged(nameof(CalendarMonthLabel));
    }

    private static IReadOnlyList<CalendarItemViewModel> BuildCalendarItems(
        IReadOnlyList<CalendarCell> cells, DateOnly today)
    {
        var items = new List<CalendarItemViewModel>();

        if (cells.Count > 0)
        {
            // Pad the first week so the 1st lands in its weekday column.
            var leadingBlanks = (int)new DateTime(cells[0].Day.Year, cells[0].Day.Month, 1).DayOfWeek;
            for (var i = 0; i < leadingBlanks; i++)
                items.Add(CalendarItemViewModel.Blank());
        }

        foreach (var cell in cells)
            items.Add(CalendarItemViewModel.ForCell(cell, cell.Day == today));

        return items;
    }

    public bool HasStreak => _streak.TotalStudyDays > 0;

    public string CurrentStreakText => _streak.Current == 1
        ? "1 day"
        : $"{_streak.Current} days";

    public string LongestStreakText => _streak.Longest == 1
        ? "1 day"
        : $"{_streak.Longest} days";

    public IReadOnlyList<CalendarItemViewModel> CalendarItems { get; private set; }
        = Array.Empty<CalendarItemViewModel>();

    public string CalendarMonthLabel { get; private set; } = string.Empty;

    private ReviewSession CurrentSession() => new(_store, _document.Current);

    // ----- Current card ---------------------------------------------------- //

    public bool HasCard => _index < _due.Count;
    public StudyCard? Current => HasCard ? _due[_index] : null;
    public bool ShowingBack => _showingBack;
    private bool CanGrade => HasCard && _showingBack;

    /// <summary>True when there were cards due and we've graded the last one.</summary>
    public bool IsDone => !HasCard && _reviewedAny;

    /// <summary>True when nothing was due to begin with (fresh, all caught up).</summary>
    public bool NoStudyCards => !HasCard && !_reviewedAny && !_hasAnyStudyCards;
    public bool AllCaughtUp => !HasCard && !_reviewedAny && _hasAnyStudyCards;

    private bool _reviewedAny;

    /// <summary>The text of the face currently showing.</summary>
    public string FaceText => Current is null
        ? string.Empty
        : (_showingBack ? Current.Back : Current.Front);

    /// <summary>The image for the current face, or null.</summary>
    public byte[]? CurrentImageBytes
    {
        get
        {
            if (Current is null) return null;
            var path = _showingBack ? Current.BackImageRelativePath : Current.FrontImageRelativePath;
            return string.IsNullOrEmpty(path) ? null : _images.GetImage(path);
        }
    }

    public bool HasCurrentImage => CurrentImageBytes is not null;

    /// <summary>"3 left" — how many due cards remain, including the current one.</summary>
    public string RemainingLabel
    {
        get
        {
            var remaining = _due.Count - _index;
            return remaining == 1 ? "1 card left" : $"{remaining} cards left";
        }
    }

    public string FlipHint => _showingBack
        ? "How well did you know it?"
        : "Click the card to reveal the answer";

    // ----- Actions --------------------------------------------------------- //

    private void Reveal()
    {
        if (!HasCard || _showingBack) return;
        _showingBack = true;
        RaiseAll();
    }

    private void Grade(ReviewGrade grade)
    {
        if (!CanGrade) return;

        var card = _due[_index];
        CurrentSession().Grade(card.Id, grade);   // advances schedule + persists
        _reviewedAny = true;

        // Record that review happened today (local), so it counts toward the
        // study streak. Recorded here, at the UI, where the local time is known;
        // the SM-2 schedule itself still uses the existing UTC day index.
        _activity.RecordToday();

        _index++;
        _showingBack = false;
        RefreshStreak();
        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(HasCard));
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(ShowingBack));
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(NoStudyCards));
        OnPropertyChanged(nameof(AllCaughtUp));
        OnPropertyChanged(nameof(FaceText));
        OnPropertyChanged(nameof(CurrentImageBytes));
        OnPropertyChanged(nameof(HasCurrentImage));
        OnPropertyChanged(nameof(RemainingLabel));
        OnPropertyChanged(nameof(FlipHint));
        RelayCommand.RaiseCanExecuteChanged();
    }
}
