namespace QuizBuilder.Core.Interfaces;

/// <summary>
/// Records the distinct LOCAL calendar days on which the person did spaced-
/// repetition review, so a study streak and a review calendar can be built.
///
/// Why this exists separately from <see cref="IReviewProgressStore"/>: a
/// <see cref="Models.ReviewState"/> keeps only each card's LAST review day, and
/// overwrites it every review — it cannot reconstruct "which days did I study".
/// A streak needs the full set of days, so this is an append-only log of days.
///
/// Quiz-sitting days are NOT stored here; they come free from attempt history
/// (each attempt has a timestamp). The streak service unions the two. A day is
/// stored as a local date (yyyy-MM-dd), bucketed at the moment of review where
/// the local time is actually known — never as a UTC instant, so an 11pm review
/// lands on the day the person perceives.
///
/// Personal state: lives beside the app, never in the shareable .qbx.
/// </summary>
public interface IStudyActivityStore
{
    /// <summary>Record that review activity happened on the given local date.</summary>
    void RecordDay(DateOnly localDay);

    /// <summary>Record that review activity happened today (local).</summary>
    void RecordToday();

    /// <summary>Every distinct local day on which review activity was recorded.</summary>
    IReadOnlyList<DateOnly> AllDays();

    /// <summary>Forget all recorded review-activity days.</summary>
    void Clear();

    /// <summary>Raised whenever the recorded set changes.</summary>
    event EventHandler? ActivityChanged;
}
