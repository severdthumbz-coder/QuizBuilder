namespace QuizBuilder.Core.Services;

/// <summary>
/// Pure navigation decisions shared by every take surface (desktop all-at-once
/// list and the mobile one-at-a-time pager), so the two cannot drift. Proven in
/// tools/port/resume_nav_port.py and covered by SittingNavigationTests.
///
/// Deliberately framework-free and boolean-in/boolean-out: it knows nothing
/// about QuestionAnswer, presenters or XAML. Callers decide "is this question
/// answered?" in their own terms and hand the sequence of flags in.
/// </summary>
public static class SittingNavigation
{
    /// <summary>
    /// Where a sitting should open, given one "answered?" flag per question in
    /// paper order: the first unanswered question, so resuming a long paper
    /// lands where work left off instead of at the top. When every question is
    /// answered (paused on the final screen, ready to submit) it opens on the
    /// last question rather than snapping back to the start. An empty paper
    /// opens at 0.
    ///
    /// On a fresh sitting every flag is false, so this is 0 -- the same place a
    /// fresh sitting has always started.
    /// </summary>
    public static int ResumeIndex(IReadOnlyList<bool> answered)
    {
        if (answered is null || answered.Count == 0) return 0;

        for (var i = 0; i < answered.Count; i++)
            if (!answered[i])
                return i;

        return answered.Count - 1;
    }

    /// <summary>
    /// Whether the taker may step back to an earlier question during the
    /// sitting. <paramref name="allowBackNavigation"/> is the author/device
    /// toggle; <paramref name="instantFeedback"/> forces it off regardless,
    /// because a question already shown Correct/Not-quite must not be
    /// re-answered -- that would make the score meaningless.
    /// </summary>
    public static bool BackNavigationEnabled(bool allowBackNavigation, bool instantFeedback) =>
        allowBackNavigation && !instantFeedback;
}
