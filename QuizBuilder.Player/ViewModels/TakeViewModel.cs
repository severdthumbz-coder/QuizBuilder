using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuizBuilder.Player.Services;

namespace QuizBuilder.Player.ViewModels;

/// <summary>
/// Drives the sitting one question at a time: a progress indicator, Prev/Next,
/// and a Submit on the last question. Each question is shown via a
/// QuestionPresenter that writes directly into the shared answer set, so this VM
/// only sequences -- it never touches per-type answer shapes.
/// </summary>
public partial class TakeViewModel : ObservableObject
{
    private readonly QuizSessionService _session;

    public TakeViewModel(QuizSessionService session)
    {
        _session = session;
        Load();
    }

    private List<QuestionPresenter> _presenters = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressLabel))]
    [NotifyPropertyChangedFor(nameof(Progress))]
    [NotifyPropertyChangedFor(nameof(IsFirst))]
    [NotifyPropertyChangedFor(nameof(IsLast))]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private int _index;

    [ObservableProperty] private QuestionPresenter? _current;
    [ObservableProperty] private string _quizTitle = "Quiz";

    public int Count => _presenters.Count;
    public bool IsFirst => Index <= 0;
    public bool IsLast => Index >= Count - 1;

    public string ProgressLabel => Count == 0 ? string.Empty : $"Question {Index + 1} of {Count}";
    public double Progress => Count == 0 ? 0 : (double)(Index + 1) / Count;

    private void Load()
    {
        var take = _session.Take;
        if (take is null) return;

        QuizTitle = _session.QuizTitle;

        // Immediate feedback (study mode) is a per-device preference; when on, each
        // presenter gets the grader so its "Check" button works. The player runs no
        // timed exams, so there's no timed-quiz case to exclude.
        var instant = PlayerPreferences.InstantFeedback;

        // Back-navigation is locked for the whole sitting when immediate feedback
        // is on (a checked question can't be re-answered) or the taker turned it
        // off. Captured once so the running sitting is stable.
        _allowBack = PlayerPreferences.BackNavigationEnabled;

        _presenters = take.Questions
            .Select(cq =>
            {
                var answer = take.AnswerFor(cq);
                var bytes = _session.Package?.GetImage(cq.Question.ImageRelativePath);
                var p = QuestionPresenter.Create(cq, answer, bytes);
                if (instant) p.InstantGrader = _session.Grader;
                return p;
            })
            .ToList();

        // Open where work resumes, not at question 1. On a fresh sitting every
        // answer is empty so this is 0; on a resumed paper it lands on the first
        // still-unanswered question -- the whole point of resume on a long quiz,
        // so the taker isn't made to trudge back through answers already given.
        // If everything is answered (paused on the last screen, ready to submit)
        // it opens on the last question rather than snapping back to the start.
        Index = ResumeIndex();
        ShowCurrent();
    }

    /// <summary>
    /// First unanswered question in paper order, or the last question when all
    /// are answered. Delegates to the shared Core helper so desktop and mobile
    /// agree (SittingNavigation.ResumeIndex).
    /// </summary>
    private int ResumeIndex() =>
        QuizBuilder.Core.Services.SittingNavigation.ResumeIndex(
            _presenters.Select(p => !p.Answer.IsEmpty).ToList());

    private void ShowCurrent() =>
        Current = Index >= 0 && Index < _presenters.Count ? _presenters[Index] : null;

    /// <summary>
    /// Whether back-navigation is permitted for this sitting at all: the
    /// per-device toggle, forced off while immediate feedback is on (a checked
    /// question must not be re-answered). Snapshotted at Load so toggling the
    /// preference mid-sitting can't change the running sitting under the taker.
    /// </summary>
    public bool AllowBack => _allowBack;
    private bool _allowBack;

    private bool CanGoPrevious => _allowBack && !IsFirst;
    private bool CanGoNext => !IsLast;

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void Previous()
    {
        if (IsFirst) return;
        Index--;
        ShowCurrent();
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next()
    {
        if (IsLast) return;
        Index++;
        ShowCurrent();
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        var take = _session.Take;
        var unanswered = take is null
            ? 0
            : take.Questions.Count(q => take.AnswerFor(q).IsEmpty);

        if (unanswered > 0)
        {
            var proceed = await Shell.Current.DisplayAlertAsync(
                "Submit quiz?",
                $"{unanswered} question(s) are unanswered and will be scored as zero. Submit anyway?",
                "Submit", "Keep going");

            if (!proceed) return;
        }

        _session.Submit();
        await Shell.Current.GoToAsync("results");
    }

    [RelayCommand]
    private Task PauseAsync() => PauseAndLeaveAsync();

    /// <summary>
    /// Snapshots the current sitting, tells the taker where to resume it, and
    /// returns to Home. Public so the back-button handler can offer "pause
    /// instead of leaving" without duplicating the save/navigate flow. Saving
    /// cannot lose work: every answer is already in the shared answer set this
    /// snapshot reads from.
    /// </summary>
    public async Task PauseAndLeaveAsync()
    {
        _session.PauseAndSave();

        await Shell.Current.DisplayAlertAsync(
            "Saved",
            "Your progress is saved. You can resume this attempt from the home screen.",
            "OK");

        // Two pops: take -> home (identity stays the root, as elsewhere).
        await Shell.Current.GoToAsync("..");
    }
}
