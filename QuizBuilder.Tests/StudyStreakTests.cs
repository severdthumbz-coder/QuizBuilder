using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// Study streaks + review calendar (StudyStreakService) and the study-activity
/// store. The streak math — current-streak grace, longest run, local-day
/// bucketing, heatmap cells — was modelled in tools/port/study_streak_port.py
/// first; these pin the same behaviour through the real C#.
/// </summary>
public class StudyStreakTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static HashSet<DateOnly> Days(params DateOnly[] days) => new(days);

    // ----- current streak -------------------------------------------------- //

    [Fact]
    public void CurrentStreakCountsBackFromToday()
    {
        var today = D(2026, 10, 12);
        var days = Days(D(2026, 10, 10), D(2026, 10, 11), D(2026, 10, 12));
        Assert.Equal(3, StudyStreakService.CurrentStreak(days, today));
    }

    [Fact]
    public void CurrentStreakGraceCountsFromYesterdayWhenTodayNotYetStudied()
    {
        var today = D(2026, 10, 12);
        var days = Days(D(2026, 10, 10), D(2026, 10, 11));
        Assert.Equal(2, StudyStreakService.CurrentStreak(days, today));
    }

    [Fact]
    public void CurrentStreakBrokenWhenNeitherTodayNorYesterday()
    {
        var today = D(2026, 10, 12);
        var days = Days(D(2026, 10, 9), D(2026, 10, 10));
        Assert.Equal(0, StudyStreakService.CurrentStreak(days, today));
    }

    [Fact]
    public void CurrentStreakStopsAtTheFirstGap()
    {
        var today = D(2026, 10, 12);
        var days = Days(D(2026, 10, 12), D(2026, 10, 11), D(2026, 10, 9), D(2026, 10, 8));
        Assert.Equal(2, StudyStreakService.CurrentStreak(days, today));
    }

    [Fact]
    public void CurrentStreakEmptyIsZero()
    {
        Assert.Equal(0, StudyStreakService.CurrentStreak(new HashSet<DateOnly>(), D(2026, 10, 12)));
    }

    // ----- longest streak -------------------------------------------------- //

    [Fact]
    public void LongestStreakPicksTheLongestRun()
    {
        var days = Days(
            D(2026, 10, 1), D(2026, 10, 2), D(2026, 10, 3),
            D(2026, 10, 10),
            D(2026, 10, 20), D(2026, 10, 21), D(2026, 10, 22), D(2026, 10, 23));
        Assert.Equal(4, StudyStreakService.LongestStreak(days));
    }

    [Fact]
    public void LongestStreakSingleDayIsOne()
    {
        Assert.Equal(1, StudyStreakService.LongestStreak(Days(D(2026, 10, 5))));
    }

    [Fact]
    public void LongestStreakEmptyIsZero()
    {
        Assert.Equal(0, StudyStreakService.LongestStreak(new HashSet<DateOnly>()));
    }

    // ----- summarize ------------------------------------------------------- //

    [Fact]
    public void SummarizeCollapsesDuplicateDaysAndReportsBoth()
    {
        var today = D(2026, 10, 12);
        // Day 12 appears twice (a review and a quiz); it is one study day.
        var activity = new[]
        {
            D(2026, 10, 11), D(2026, 10, 12), D(2026, 10, 12),
            D(2026, 1, 1), D(2026, 1, 2), D(2026, 1, 3),   // old run of 3
        };

        var s = StudyStreakService.Summarize(activity, today);

        Assert.Equal(2, s.Current);               // 11 + 12
        Assert.Equal(3, s.Longest);               // the January run
        Assert.Equal(5, s.TotalStudyDays);        // distinct days
        Assert.True(s.Longest >= s.Current);
    }

    [Fact]
    public void SummarizeEmptyIsEmpty()
    {
        var s = StudyStreakService.Summarize(Array.Empty<DateOnly>(), D(2026, 10, 12));
        Assert.Equal(0, s.Current);
        Assert.Equal(0, s.Longest);
        Assert.Equal(0, s.TotalStudyDays);
    }

    // ----- calendar cells -------------------------------------------------- //

    [Fact]
    public void MonthCellsSpanTheWholeMonthWithCountsAndStreakFlags()
    {
        var today = D(2026, 10, 12);
        var activity = new[]
        {
            D(2026, 10, 11), D(2026, 10, 12), D(2026, 10, 12), D(2026, 10, 3),
        };

        var cells = StudyStreakService.MonthCells(activity, 2026, 10, today);

        Assert.Equal(31, cells.Count);

        var oct12 = cells.Single(c => c.Day == D(2026, 10, 12));
        var oct11 = cells.Single(c => c.Day == D(2026, 10, 11));
        var oct3 = cells.Single(c => c.Day == D(2026, 10, 3));
        var oct5 = cells.Single(c => c.Day == D(2026, 10, 5));

        Assert.Equal(2, oct12.Count);
        Assert.True(oct12.InCurrentStreak);
        Assert.Equal(1, oct11.Count);
        Assert.True(oct11.InCurrentStreak);
        Assert.Equal(1, oct3.Count);
        Assert.False(oct3.InCurrentStreak);     // has activity but not in the current run
        Assert.Equal(0, oct5.Count);
        Assert.False(oct5.HasActivity);
    }

    [Fact]
    public void CurrentStreakDaysAnchorsAtYesterdayUnderGrace()
    {
        var today = D(2026, 10, 12);
        var days = Days(D(2026, 10, 10), D(2026, 10, 11));   // not today
        var set = StudyStreakService.CurrentStreakDays(days, today);
        Assert.Equal(Days(D(2026, 10, 10), D(2026, 10, 11)), set);
    }

    // ----- StudyActivityStore --------------------------------------------- //

    [Fact]
    public void ActivityStoreRecordsDistinctDaysAndRoundTrips()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var store = new StudyActivityStore(dir);
            store.RecordDay(D(2026, 10, 1));
            store.RecordDay(D(2026, 10, 1));   // same day again -> no duplicate
            store.RecordDay(D(2026, 10, 2));

            var reopened = new StudyActivityStore(dir);
            var days = reopened.AllDays();

            Assert.Equal(2, days.Count);
            Assert.Contains(D(2026, 10, 1), days);
            Assert.Contains(D(2026, 10, 2), days);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ActivityStoreClearEmptiesIt()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var store = new StudyActivityStore(dir);
            store.RecordDay(D(2026, 10, 1));
            store.Clear();

            Assert.Empty(store.AllDays());
            Assert.Empty(new StudyActivityStore(dir).AllDays());   // persisted
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ActivityStoreToleratesACorruptFile()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "study-activity.json"), "{ not an array");
            var store = new StudyActivityStore(dir);

            Assert.Empty(store.AllDays());     // no throw, starts fresh
            store.RecordDay(D(2026, 10, 1));   // and is usable afterwards
            Assert.Single(store.AllDays());
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ActivityStoreIgnoresMalformedDateLines()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            // Valid JSON array, but one entry is not a date.
            File.WriteAllText(Path.Combine(dir, "study-activity.json"),
                "[\"2026-10-01\",\"not-a-date\",\"2026-10-02\"]");
            var store = new StudyActivityStore(dir);

            var days = store.AllDays();
            Assert.Equal(2, days.Count);
            Assert.Contains(D(2026, 10, 1), days);
            Assert.Contains(D(2026, 10, 2), days);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ActivityStoreRaisesChangedOnlyOnARealChange()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var store = new StudyActivityStore(dir);
            var raised = 0;
            store.ActivityChanged += (_, _) => raised++;

            store.RecordDay(D(2026, 10, 1));   // new -> raises
            store.RecordDay(D(2026, 10, 1));   // duplicate -> no raise

            Assert.Equal(1, raised);
        }
        finally { Directory.Delete(dir, true); }
    }
}
