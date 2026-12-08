using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.Controls;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;
using QuizBuilder.Player.Services;

namespace QuizBuilder.Player.ViewModels;

/// <summary>One section's accuracy, for the "areas to improve" list.</summary>
public sealed class SectionRow
{
    public SectionRow(SectionPerformance s)
    {
        Title = s.Title;
        AccuracyText = $"{s.Accuracy * 100:0}%";
        Detail = $"{s.Correct}/{s.Graded} correct";
    }

    public string Title { get; }
    public string AccuracyText { get; }
    public string Detail { get; }
}

/// <summary>
/// The phone analytics screen -- the mobile counterpart of the desktop Analytics
/// tab. Same Core math (QuizStatisticsService, proven in analytics_port.py); this
/// VM only shapes it for display and offers a one-tap "practise my wrong answers".
/// </summary>
public partial class AnalyticsViewModel : ObservableObject
{
    private readonly QuizSessionService _session;
    private readonly IAttemptHistoryService _history;

    public AnalyticsViewModel(QuizSessionService session, IAttemptHistoryService history)
    {
        _session = session;
        _history = history;
        QuizTitle = _session.QuizTitle;
        Reload();
    }

    public void Attach()
    {
        _history.HistoryChanged -= OnHistoryChanged;   // idempotent
        _history.HistoryChanged += OnHistoryChanged;
        Reload();
    }

    public void Detach() => _history.HistoryChanged -= OnHistoryChanged;

    private void OnHistoryChanged(object? sender, EventArgs e) => Reload();

    [ObservableProperty] private string _quizTitle = "Quiz";

    // Generated property: HasStatistics. It raises its own change notification, so
    // it must NOT list itself in [NotifyPropertyChangedFor] (MVVMTK0015).
    [ObservableProperty]
    private bool _hasStatistics;

    [ObservableProperty] private string _attemptsText = "";
    [ObservableProperty] private string _latestText = "—";
    [ObservableProperty] private string _averageText = "—";
    [ObservableProperty] private string _bestText = "—";
    [ObservableProperty] private string _passFailText = "";
    [ObservableProperty] private string _averageTimeText = "—";

    // Time to pass
    [ObservableProperty] private bool _hasProjection;
    [ObservableProperty] private string _projectionHeadline = "";
    [ObservableProperty] private string? _projectionAttemptsText;
    [ObservableProperty] private string? _projectionStudyText;
    [ObservableProperty] private bool _showNoTrendNote;

    // Areas to improve
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSections))]
    private ObservableCollection<SectionRow> _sections = new();

    // Practice
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWrong))]
    [NotifyCanExecuteChangedFor(nameof(PracticeWrongCommand))]
    private int _wrongCount;

    public bool HasSections => Sections.Count > 0;
    public bool HasWrong => WrongCount > 0;

    public string PracticeLabel => WrongCount switch
    {
        0 => "Practise wrong answers",
        1 => "Practise 1 wrong answer",
        var n => $"Practise {n} wrong answers",
    };

    private Guid QuizId => _session.Loaded?.Document.Id ?? Guid.Empty;

    private void Reload()
    {
        var records = _history.ForQuizAndTaker(QuizId, _session.CurrentTakerEmailKey).ToList();
        var stats = QuizStatisticsService.Compute(records, _session.Settings.PassPercentage);

        HasStatistics = stats.HasAnyAttempts;

        AttemptsText = stats.AttemptCount == 1 ? "1 attempt" : $"{stats.AttemptCount} attempts";
        LatestText = Pct(stats.LatestPercentage);
        AverageText = Pct(stats.AveragePercentage);
        BestText = Pct(stats.BestPercentage);
        PassFailText = $"{stats.PassCount} passed · {stats.FailCount} failed";
        AverageTimeText = stats.AverageElapsedSeconds is { } s
            ? $"{s / 60}m {s % 60:00}s average" : "—";

        var p = stats.Projection;
        HasProjection = p.AlreadyPassing || p.AttemptsToPass is not null || p.StudyMinutes is not null;
        ProjectionHeadline = p.AlreadyPassing
            ? "You're already passing 🎉"
            : HasProjection ? "Estimated effort to reach the pass mark"
                            : "Not enough data yet for an estimate.";
        ProjectionAttemptsText = (!p.AlreadyPassing && p.AttemptsToPass is { } a)
            ? (a == 1 ? "~1 more attempt at your current rate"
                      : $"~{a} more attempts at your current rate")
            : null;
        ProjectionStudyText = (!p.AlreadyPassing && p.StudyMinutes is { } m && m > 0)
            ? (m >= 60 ? $"~{m / 60}h {m % 60:00}m of focused study on weak areas"
                       : $"~{m} min of focused study on weak areas")
            : null;
        ShowNoTrendNote = !p.AlreadyPassing && p.AttemptsToPass is null && p.StudyMinutes is not null;

        Sections = new ObservableCollection<SectionRow>(stats.Sections.Select(x => new SectionRow(x)));

        WrongCount = _session.WrongAnswerCount();
        OnPropertyChanged(nameof(HasSections));
        OnPropertyChanged(nameof(HasWrong));
        OnPropertyChanged(nameof(PracticeLabel));
    }

    private static string Pct(double? v) => v is { } d ? $"{d:0.#}%" : "—";

    [RelayCommand(CanExecute = nameof(HasWrong))]
    private async Task PracticeWrongAsync()
    {
        var take = _session.StartPractice();
        if (take is null) return;
        await Shell.Current.GoToAsync("take");
    }
}
