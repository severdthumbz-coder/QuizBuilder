namespace QuizBuilder.Core.Services;

/// <summary>One day in the review-calendar heatmap.</summary>
public sealed class CalendarCell
{
    public CalendarCell(DateOnly day, int count, bool inCurrentStreak)
    {
        Day = day;
        Count = count;
        InCurrentStreak = inCurrentStreak;
    }

    public DateOnly Day { get; }

    /// <summary>Number of study activities that day (0 = none). Drives shading.</summary>
    public int Count { get; }

    /// <summary>True when this day is part of the current streak (for an accent).</summary>
    public bool InCurrentStreak { get; }

    public bool HasActivity => Count > 0;
}

/// <summary>Current and longest streak, computed over a set of study days.</summary>
public sealed class StreakSummary
{
    public int Current { get; init; }
    public int Longest { get; init; }
    public int TotalStudyDays { get; init; }

    public static StreakSummary Empty { get; } = new();
}

/// <summary>
/// Study streaks and the review-calendar heatmap, computed from the LOCAL
/// calendar days on which the person did anything — a spaced-repetition review
/// or a quiz sitting. The two sources are unioned by the caller and handed in as
/// already-bucketed local dates; this service is pure date math.
///
/// The rules (proven in tools/port/study_streak_port.py):
///   - Current streak: consecutive days ending at today, with a grace so a
///     streak alive yesterday is not reported as broken merely because today is
///     not over and nothing has been done yet. Anchor at today if studied today,
///     else yesterday if studied yesterday, else zero.
///   - Longest streak: the longest consecutive run anywhere in history.
///   - Heatmap: per-day activity counts over a month window, with the current
///     streak's days flagged for highlighting.
/// </summary>
public static class StudyStreakService
{
    /// <summary>
    /// Streak summary from activity days. <paramref name="activityDays"/> may
    /// contain duplicates (several activities in a day); they collapse to one
    /// study day. <paramref name="today"/> is the local "today".
    /// </summary>
    public static StreakSummary Summarize(IEnumerable<DateOnly> activityDays, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(activityDays);

        var days = new HashSet<DateOnly>(activityDays);
        if (days.Count == 0) return StreakSummary.Empty;

        return new StreakSummary
        {
            Current = CurrentStreak(days, today),
            Longest = LongestStreak(days),
            TotalStudyDays = days.Count,
        };
    }

    public static int CurrentStreak(ISet<DateOnly> days, DateOnly today)
    {
        if (days.Count == 0) return 0;

        DateOnly anchor;
        if (days.Contains(today)) anchor = today;
        else if (days.Contains(today.AddDays(-1))) anchor = today.AddDays(-1);
        else return 0;

        var count = 0;
        var cursor = anchor;
        while (days.Contains(cursor))
        {
            count++;
            cursor = cursor.AddDays(-1);
        }
        return count;
    }

    public static int LongestStreak(ISet<DateOnly> days)
    {
        if (days.Count == 0) return 0;

        var best = 0;
        foreach (var d in days)
        {
            // Measure each run once, from its start (no day immediately before).
            if (days.Contains(d.AddDays(-1))) continue;

            var length = 0;
            var cursor = d;
            while (days.Contains(cursor))
            {
                length++;
                cursor = cursor.AddDays(1);
            }
            if (length > best) best = length;
        }
        return best;
    }

    /// <summary>The exact set of days making up the current streak (for highlight).</summary>
    public static HashSet<DateOnly> CurrentStreakDays(ISet<DateOnly> days, DateOnly today)
    {
        var n = CurrentStreak(days, today);
        if (n == 0) return new HashSet<DateOnly>();

        var anchor = days.Contains(today) ? today : today.AddDays(-1);
        var set = new HashSet<DateOnly>();
        for (var i = 0; i < n; i++) set.Add(anchor.AddDays(-i));
        return set;
    }

    /// <summary>
    /// Per-day cells for one month, in date order. Activity counts come from the
    /// (possibly duplicate-bearing) <paramref name="activityDays"/>; current-
    /// streak days are flagged.
    /// </summary>
    public static IReadOnlyList<CalendarCell> MonthCells(
        IEnumerable<DateOnly> activityDays, int year, int month, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(activityDays);

        var all = activityDays.ToList();

        var counts = new Dictionary<DateOnly, int>();
        foreach (var d in all)
            counts[d] = counts.GetValueOrDefault(d) + 1;

        var distinct = new HashSet<DateOnly>(all);
        var streakDays = CurrentStreakDays(distinct, today);

        var cells = new List<CalendarCell>();
        var daysInMonth = DateTime.DaysInMonth(year, month);
        for (var day = 1; day <= daysInMonth; day++)
        {
            var date = new DateOnly(year, month, day);
            cells.Add(new CalendarCell(
                date,
                counts.GetValueOrDefault(date),
                streakDays.Contains(date)));
        }

        return cells;
    }
}
