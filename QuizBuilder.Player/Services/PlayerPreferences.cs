using Microsoft.Maui.Storage;

namespace QuizBuilder.Player.Services;

/// <summary>
/// Per-device player preferences, stored in MAUI Preferences. These are the
/// phone-app's own settings (the desktop's QuizSettings don't travel in the .qbx),
/// so the player keeps its study options here.
/// </summary>
public static class PlayerPreferences
{
    private const string KeyInstantFeedback = "player.instantFeedback";
    private const string KeyAllowBackNavigation = "player.allowBackNavigation";

    /// <summary>
    /// Immediate feedback / study mode: when on, the take screen shows a "Check"
    /// button on each question that reveals right/wrong and the explanation before
    /// moving on. Off by default (a plain run grades only at the end).
    /// </summary>
    public static bool InstantFeedback
    {
        get => Preferences.Default.Get(KeyInstantFeedback, false);
        set => Preferences.Default.Set(KeyInstantFeedback, value);
    }

    /// <summary>
    /// Whether the taker may step back to an earlier question and change its
    /// answer during a sitting. On by default (free navigation). Turned off for
    /// first-instinct / exam-style runs. Mirrors the desktop's
    /// QuizSettings.AllowBackNavigation, but per-device here since the .qbx
    /// carries no player settings.
    ///
    /// Immediate feedback forces back-navigation off regardless of this value:
    /// once a question has been checked, returning to flip it would corrupt the
    /// score. Callers gate on <see cref="BackNavigationEnabled"/>, which folds
    /// both in, rather than reading this flag directly.
    /// </summary>
    public static bool AllowBackNavigation
    {
        get => Preferences.Default.Get(KeyAllowBackNavigation, true);
        set => Preferences.Default.Set(KeyAllowBackNavigation, value);
    }

    /// <summary>
    /// The effective back-navigation permission for a sitting: the author/device
    /// toggle, forced off whenever immediate feedback is on. This is the single
    /// value the pager should consult.
    /// </summary>
    public static bool BackNavigationEnabled =>
        QuizBuilder.Core.Services.SittingNavigation.BackNavigationEnabled(AllowBackNavigation, InstantFeedback);
}
