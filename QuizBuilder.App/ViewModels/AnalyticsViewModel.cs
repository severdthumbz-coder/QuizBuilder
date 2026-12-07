using System.Collections.ObjectModel;
using QuizBuilder.App.Services;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.ViewModels;

/// <summary>One section's performance as a row on the analytics screen.</summary>
public sealed class SectionRowViewModel
{
    public SectionRowViewModel(SectionPerformance s)
    {
        Title = s.Title;
        Accuracy = s.Accuracy;
        AccuracyText = $"{s.Accuracy * 100:0}%";
        Detail = $"{s.Correct}/{s.Graded} correct";
    }

    public string Title { get; }
    public double Accuracy { get; }
    public string AccuracyText { get; }
    public string Detail { get; }
}

/// <summary>
/// The Analytics tab: how the taker is doing on this quiz, which sections to work
/// on, a one-click route to retake the trouble areas, and a rough time-to-pass
/// estimate. Reads the same attempt history as the Take tab; all the number
/// crunching lives in <see cref="QuizStatisticsService"/> (proven in
/// tools/port/analytics_port.py). This VM only shapes it for display.
/// </summary>
public sealed class AnalyticsViewModel : ViewModelBase
{
    private readonly IQuizDocumentService _document;
    private readonly ISettingsService _settings;
    private readonly IAttemptHistoryService _history;
    private readonly INavigationService _navigation;

    private bool _stale = true;

    public AnalyticsViewModel(
        IQuizDocumentService document,
        ISettingsService settings,
        IAttemptHistoryService history,
        INavigationService navigation)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));

        Sections = new ObservableCollection<SectionRowViewModel>();
        WeakSections = new ObservableCollection<SectionRowViewModel>();

        _document.DocumentChanged += (_, _) => MarkStale();
        _settings.SettingsChanged += (_, _) => MarkStale();
        _history.HistoryChanged += (_, _) => MarkStale();

        RetakeTroubleCommand = new RelayCommand(
            () => _navigation.NavigateTo(NavDestination.Take),
            () => HasWeakAreas);

        Refresh();
    }

    public RelayCommand RetakeTroubleCommand { get; }

    public QuizStatistics Statistics { get; private set; } = QuizStatistics.Empty;

    public ObservableCollection<SectionRowViewModel> Sections { get; }
    public ObservableCollection<SectionRowViewModel> WeakSections { get; }

    public bool HasStatistics => Statistics.HasAnyAttempts;
    public bool HasSections => Sections.Count > 0;
    public bool HasWeakAreas => WeakSections.Count > 0;

    // --- headline numbers ---------------------------------------------------- //

    public string AttemptsText => Statistics.AttemptCount == 1
        ? "1 attempt" : $"{Statistics.AttemptCount} attempts";

    public string AverageText => Pct(Statistics.AveragePercentage);
    public string BestText => Pct(Statistics.BestPercentage);
    public string LatestText => Pct(Statistics.LatestPercentage);
    public string PassFailText => $"{Statistics.PassCount} passed · {Statistics.FailCount} failed";

    public string AverageTimeText => Statistics.AverageElapsedSeconds is { } s
        ? $"{s / 60}m {s % 60:00}s average"
        : "—";

    // --- time-to-pass estimate ----------------------------------------------- //

    public bool HasProjection =>
        Statistics.Projection.AlreadyPassing
        || Statistics.Projection.AttemptsToPass is not null
        || Statistics.Projection.StudyMinutes is not null;

    /// <summary>The headline line of the estimate card.</summary>
    public string ProjectionHeadline
    {
        get
        {
            var p = Statistics.Projection;
            if (p.AlreadyPassing) return "You're already passing 🎉";
            if (!HasProjection) return "Not enough data yet for an estimate.";
            return "Estimated effort to reach the pass mark";
        }
    }

    /// <summary>The attempts line, or null to hide it.</summary>
    public string? ProjectionAttemptsText
    {
        get
        {
            var p = Statistics.Projection;
            if (p.AlreadyPassing || p.AttemptsToPass is not { } a) return null;
            return a == 1 ? "~1 more attempt at your current rate of improvement"
                          : $"~{a} more attempts at your current rate of improvement";
        }
    }

    /// <summary>The study-time line, or null to hide it.</summary>
    public string? ProjectionStudyText
    {
        get
        {
            var p = Statistics.Projection;
            if (p.AlreadyPassing || p.StudyMinutes is not { } m || m <= 0) return null;
            return m >= 60
                ? $"~{m / 60}h {m % 60:00}m of focused study on your weak areas"
                : $"~{m} min of focused study on your weak areas";
        }
    }

    /// <summary>Shown when the trend is flat/declining so no attempt count exists.</summary>
    public bool ShowNoTrendNote =>
        !Statistics.Projection.AlreadyPassing
        && Statistics.Projection.AttemptsToPass is null
        && Statistics.Projection.StudyMinutes is not null;

    public bool HasTimingData => Statistics.HasTimingData;

    public string RetakeLabel => WeakSections.Count switch
    {
        0 => "Retake trouble areas",
        1 => "Retake trouble areas (1 weak section)",
        var n => $"Retake trouble areas ({n} weak sections)",
    };

    private static string Pct(double? v) => v is { } d ? $"{d:0.#}%" : "—";

    public void EnsureFresh()
    {
        if (_stale) Refresh();
    }

    private void MarkStale()
    {
        _stale = true;
        Refresh();   // cheap; keeps the tab live if it's visible
    }

    private void Refresh()
    {
        var records = _history.ForQuiz(_document.Current.Id);
        Statistics = QuizStatisticsService.Compute(records, _settings.Current.Quiz.PassPercentage);

        Sections.Clear();
        foreach (var s in Statistics.Sections) Sections.Add(new SectionRowViewModel(s));

        WeakSections.Clear();
        foreach (var s in Statistics.WeakSections) WeakSections.Add(new SectionRowViewModel(s));

        _stale = false;

        OnPropertyChanged(nameof(Statistics));
        OnPropertyChanged(nameof(HasStatistics));
        OnPropertyChanged(nameof(HasSections));
        OnPropertyChanged(nameof(HasWeakAreas));
        OnPropertyChanged(nameof(AttemptsText));
        OnPropertyChanged(nameof(AverageText));
        OnPropertyChanged(nameof(BestText));
        OnPropertyChanged(nameof(LatestText));
        OnPropertyChanged(nameof(PassFailText));
        OnPropertyChanged(nameof(AverageTimeText));
        OnPropertyChanged(nameof(HasProjection));
        OnPropertyChanged(nameof(ProjectionHeadline));
        OnPropertyChanged(nameof(ProjectionAttemptsText));
        OnPropertyChanged(nameof(ProjectionStudyText));
        OnPropertyChanged(nameof(ShowNoTrendNote));
        OnPropertyChanged(nameof(HasTimingData));
        OnPropertyChanged(nameof(RetakeLabel));
        RelayCommand.RaiseCanExecuteChanged();
    }
}
