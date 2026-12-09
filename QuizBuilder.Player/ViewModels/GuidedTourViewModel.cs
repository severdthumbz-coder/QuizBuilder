using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.Storage;

namespace QuizBuilder.Player.ViewModels;

/// <summary>One step of the guided tour: a short title and a sentence or two.</summary>
public sealed record TourStep(string Title, string Body);

/// <summary>
/// A first-run guided tour overlay for the player. Deliberately content-only and
/// self-contained -- no highlighting of specific controls (fragile on a scrolling
/// mobile layout); it simply walks the learner through what the player does, in
/// the order they'll meet it. Mirrors the desktop tour's intent, rewritten for the
/// mobile flow (open -> take -> study -> history).
///
/// "Seen" is persisted in MAUI Preferences so it shows once; the learner can
/// replay it from the home screen. Shows/advances are pure view state, so there's
/// nothing to prove in a port.
/// </summary>
public partial class GuidedTourViewModel : ObservableObject
{
    // Bumped if the steps change enough that returning users should see it again.
    // v2 (b77): added immediate-feedback study mode and resume-where-you-left-off.
    private const string SeenKey = "guided_tour_seen_v2";

    private readonly IReadOnlyList<TourStep> _steps = PlayerTourContent.Steps;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentStep))]
    [NotifyPropertyChangedFor(nameof(Position))]
    [NotifyPropertyChangedFor(nameof(IsFirst))]
    [NotifyPropertyChangedFor(nameof(IsLast))]
    [NotifyPropertyChangedFor(nameof(NextLabel))]
    private int _index;

    [ObservableProperty]
    private bool _isVisible;

    public TourStep CurrentStep => _steps[Index];

    /// <summary>e.g. "2 of 5" for the little progress line.</summary>
    public string Position => $"{Index + 1} of {_steps.Count}";

    public bool IsFirst => Index == 0;
    public bool IsLast => Index == _steps.Count - 1;

    /// <summary>The primary button reads "Next" until the last step, then "Done".</summary>
    public string NextLabel => IsLast ? "Done" : "Next";

    /// <summary>
    /// Shows the tour automatically the first time only. Call from the home
    /// screen's appear. Returns without showing once the learner has seen it.
    /// </summary>
    public void MaybeShowOnFirstRun()
    {
        if (Preferences.Default.Get(SeenKey, false)) return;
        Start();
    }

    /// <summary>Shows the tour from step one (used by first-run and manual replay).</summary>
    public void Start()
    {
        Index = 0;
        IsVisible = true;
    }

    [RelayCommand]
    private void Next()
    {
        if (IsLast) { Finish(); return; }
        Index++;
    }

    [RelayCommand]
    private void Back()
    {
        if (Index > 0) Index--;
    }

    [RelayCommand]
    private void Skip() => Finish();

    private void Finish()
    {
        IsVisible = false;
        Preferences.Default.Set(SeenKey, true);
    }
}

/// <summary>
/// The player tour's steps. Kept separate from the VM so the copy is easy to find
/// and edit, the same reason the desktop keeps OnboardingContent apart.
/// </summary>
public static class PlayerTourContent
{
    public static readonly IReadOnlyList<TourStep> Steps = new[]
    {
        new TourStep(
            "Welcome to the Quiz Player",
            "This is the companion to Quiz Builder on your computer. It opens the quizzes you export and lets you take them, study them, and track how you do — all offline on this device."),

        new TourStep(
            "Open a quiz",
            "Tap “Choose file” to open a .qbx quiz exported from Quiz Builder, or open one straight from another app's share menu. Once it's loaded you'll see its title and question count."),

        new TourStep(
            "Take it",
            "“Start quiz” runs the quiz as the author set it up — timing, pass mark and question order included. Flip “Immediate feedback” on first and each question gets a “Check answer” button that shows right/wrong and the explanation as you go — great for studying. You can pause partway and resume later; resuming picks up at the first question you haven't answered yet, not back at the start."),

        new TourStep(
            "Study, don't just test",
            "“Flash cards” flips through the quiz's study cards, and “Spaced repetition” brings cards back just as you're about to forget them. Both are separate from a graded sitting."),

        new TourStep(
            "See how you did",
            "“View history” lists your past attempts; open one to review each question with your answer, the correct answer, and any explanation. “Analytics” shows your progress, which sections to work on, a time-to-pass estimate, and a one-tap way to practise the questions you keep getting wrong. You can replay this tour any time from the home screen."),
    };
}
