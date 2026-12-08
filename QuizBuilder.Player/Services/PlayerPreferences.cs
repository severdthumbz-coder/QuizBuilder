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
}
