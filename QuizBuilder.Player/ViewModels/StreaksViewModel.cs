using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;

namespace QuizBuilder.Player.ViewModels;

/// <summary>One day cell in the streak calendar (or a blank spacer).</summary>
public sealed class StreakDay
{
    public string DayNumber { get; init; } = string.Empty;
    public bool HasActivity { get; init; }
    public bool InStreak { get; init; }
    public bool IsToday { get; init; }
    public bool IsBlank { get; init; }

    public static StreakDay Blank() => new() { IsBlank = true };
}

/// <summary>
/// Study streaks on the phone, mirroring the desktop Review calendar. A study day
/// is any real study activity (finishing a quiz, or a review session). All the
/// streak maths lives in <see cref="StudyStreakService"/> -- this just shapes a
/// month grid and the current/longest numbers for display.
/// </summary>
public partial class StreaksViewModel : ObservableObject
{
    private readonly IStudyActivityStore _activity;

    [ObservableProperty] private int _current;
    [ObservableProperty] private int _longest;
    [ObservableProperty] private int _totalDays;
    [ObservableProperty] private string _monthLabel = string.Empty;
    [ObservableProperty] private bool _hasActivity;

    public ObservableCollection<StreakDay> Days { get; } = new();
    public string[] WeekdayHeadings { get; } = { "S", "M", "T", "W", "T", "F", "S" };

    public StreaksViewModel(IStudyActivityStore activity)
    {
        _activity = activity;
        Refresh();
    }

    public void Refresh()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = _activity.AllDays();

        var summary = StudyStreakService.Summarize(days, today);
        Current = summary.Current;
        Longest = summary.Longest;
        TotalDays = summary.TotalStudyDays;
        HasActivity = summary.TotalStudyDays > 0;

        MonthLabel = new DateTime(today.Year, today.Month, 1)
            .ToString("MMMM yyyy", CultureInfo.CurrentCulture);

        Days.Clear();

        // Pad so day 1 lands under its weekday column (Sunday-first grid).
        var first = new DateOnly(today.Year, today.Month, 1);
        var lead = (int)first.DayOfWeek;   // Sunday = 0
        for (var i = 0; i < lead; i++) Days.Add(StreakDay.Blank());

        foreach (var cell in StudyStreakService.MonthCells(days, today.Year, today.Month, today))
        {
            Days.Add(new StreakDay
            {
                DayNumber = cell.Day.Day.ToString(CultureInfo.CurrentCulture),
                HasActivity = cell.HasActivity,
                InStreak = cell.InCurrentStreak,
                IsToday = cell.Day == today,
            });
        }
    }
}
