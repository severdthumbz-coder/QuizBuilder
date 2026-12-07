using QuizBuilder.Core.Interfaces;

namespace QuizBuilder.Core.Services;

/// <summary>One question's difficulty across a quiz's attempts.</summary>
public sealed class QuestionDifficulty
{
    public QuestionDifficulty(string prompt, int timesWrong, int timesGraded)
    {
        Prompt = prompt;
        TimesWrong = timesWrong;
        TimesGraded = timesGraded;
    }

    public string Prompt { get; }

    /// <summary>Auto-graded appearances marked wrong.</summary>
    public int TimesWrong { get; }

    /// <summary>Auto-graded appearances (the denominator; essays never counted).</summary>
    public int TimesGraded { get; }

    /// <summary>0..1. TimesGraded is never zero for an entry that exists.</summary>
    public double MissRate => TimesGraded == 0 ? 0 : (double)TimesWrong / TimesGraded;
}

/// <summary>How a taker is doing in one section, across a quiz's attempts.</summary>
public sealed class SectionPerformance
{
    public SectionPerformance(string title, int graded, int correct, int? totalSeconds)
    {
        Title = title;
        Graded = graded;
        Correct = correct;
        TotalSeconds = totalSeconds;
    }

    public string Title { get; }

    /// <summary>Auto-graded question appearances in this section.</summary>
    public int Graded { get; }

    /// <summary>Of those, how many were correct.</summary>
    public int Correct { get; }

    /// <summary>0..1. Graded is never zero for an entry that exists.</summary>
    public double Accuracy => Graded == 0 ? 0 : (double)Correct / Graded;

    /// <summary>Total seconds spent in this section across attempts, when timing
    /// was recorded (b68+). Null when no visited question carried timing.</summary>
    public int? TotalSeconds { get; }
}

/// <summary>
/// A rough, clearly-labelled projection of what it takes to reach the pass mark,
/// blending the score trend with the weak-area gap. Any field may be null when
/// there isn't enough signal (e.g. a flat trend gives no attempt count).
/// Proven in tools/port/analytics_port.py.
/// </summary>
public sealed class PassProjection
{
    /// <summary>True when the latest attempt already meets the pass mark.</summary>
    public bool AlreadyPassing { get; init; }

    /// <summary>Estimated further attempts to reach the pass mark, from the trend
    /// slope. Null when the trend is flat/declining or there's too little data.</summary>
    public int? AttemptsToPass { get; init; }

    /// <summary>Estimated focused-study minutes to close the gap, from the number
    /// of weak questions scaled by the gap. Null when there's no data.</summary>
    public int? StudyMinutes { get; init; }

    public static PassProjection None { get; } = new();
}

/// <summary>Aggregate statistics for one quiz (one taker, or everyone).</summary>
public sealed class QuizStatistics
{
    public int AttemptCount { get; init; }

    /// <summary>Attempts that had something auto-gradeable (a percentage).</summary>
    public int GradedAttemptCount { get; init; }

    /// <summary>Mean percentage over graded attempts. Null when none were graded.</summary>
    public double? AveragePercentage { get; init; }

    public double? BestPercentage { get; init; }

    /// <summary>The most recent attempt's percentage (by time). Null if all-essay.</summary>
    public double? LatestPercentage { get; init; }

    public int PassCount { get; init; }
    public int FailCount { get; init; }

    /// <summary>Mean sitting length in seconds. Null when there are no attempts.</summary>
    public int? AverageElapsedSeconds { get; init; }

    /// <summary>Questions ordered hardest-first (miss rate, then misses, then prompt).</summary>
    public IReadOnlyList<QuestionDifficulty> Hardest { get; init; } = Array.Empty<QuestionDifficulty>();

    /// <summary>Percentage of each graded attempt in time order, for a trend line.</summary>
    public IReadOnlyList<double> PercentageTrend { get; init; } = Array.Empty<double>();

    /// <summary>Per-section performance, worst-accuracy first. Empty when no
    /// attempt carried section info (older records).</summary>
    public IReadOnlyList<SectionPerformance> Sections { get; init; } = Array.Empty<SectionPerformance>();

    /// <summary>Sections below the pass mark, worst first -- the "areas to
    /// improve". A subset of <see cref="Sections"/>.</summary>
    public IReadOnlyList<SectionPerformance> WeakSections { get; init; } = Array.Empty<SectionPerformance>();

    /// <summary>The rough time-to-pass projection. Never null (may be None).</summary>
    public PassProjection Projection { get; init; } = PassProjection.None;

    /// <summary>True when at least one attempt recorded per-question timing (b68+),
    /// so the UI can show time stats rather than "no timing data yet".</summary>
    public bool HasTimingData { get; init; }

    public bool HasAnyAttempts => AttemptCount > 0;

    public static QuizStatistics Empty { get; } = new();
}

/// <summary>
/// Computes per-quiz statistics from stored attempts. Pure over the records it is
/// given — the caller decides which attempts (a quiz's, optionally one taker's).
///
/// The aggregates and their edge cases (essays never counted as failures or as
/// "hardest", all-essay attempts contributing no percentage, miss-rate ordering)
/// were proven in tools/port/wrong_answers_stats_port.py first.
/// </summary>
public static class QuizStatisticsService
{
    /// <param name="passPercentage">
    /// The quiz's pass mark (0..100), used for the weak-section cut-off and the
    /// time-to-pass projection. When null, those are skipped (sections still
    /// computed, but none flagged weak and no projection).
    /// </param>
    public static QuizStatistics Compute(
        IReadOnlyList<AttemptRecord> attempts, double? passPercentage = null)
    {
        ArgumentNullException.ThrowIfNull(attempts);

        if (attempts.Count == 0) return QuizStatistics.Empty;

        var byTime = attempts.OrderBy(a => a.TakenAt).ToList();

        var graded = attempts.Where(a => a.Percentage is not null).ToList();
        var pcts = graded.Select(a => a.Percentage!.Value).ToList();

        var passCount = attempts.Count(a => a.Passed == true);
        var failCount = attempts.Count(a => a.Passed == false);

        var avgElapsed = (int)Math.Round(attempts.Average(a => a.ElapsedSeconds));

        // Per-question difficulty: only auto-graded appearances count, so essays
        // never inflate "hardest".
        var wrong = new Dictionary<string, int>(StringComparer.Ordinal);
        var gradedCount = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var attempt in attempts)
        {
            foreach (var rec in attempt.Questions)
            {
                if (rec.IsCorrect is null) continue;   // not auto-graded

                gradedCount[rec.Prompt] = gradedCount.GetValueOrDefault(rec.Prompt) + 1;
                if (rec.IsCorrect == false)
                    wrong[rec.Prompt] = wrong.GetValueOrDefault(rec.Prompt) + 1;
            }
        }

        var hardest = gradedCount.Keys
            .Select(p => new QuestionDifficulty(p, wrong.GetValueOrDefault(p), gradedCount[p]))
            .OrderByDescending(d => d.MissRate)
            .ThenByDescending(d => d.TimesWrong)
            .ThenBy(d => d.Prompt, StringComparer.Ordinal)
            .ToList();

        // --- per-section accuracy + timing ("areas to improve") --------------- //
        // Group auto-graded appearances by section (captured at attempt time).
        // Records with no section (older history) fall into no group and simply
        // don't contribute. Keyed by title so a renamed/removed section still
        // reads sensibly from what was stored.
        var secGraded = new Dictionary<string, int>(StringComparer.Ordinal);
        var secCorrect = new Dictionary<string, int>(StringComparer.Ordinal);
        var secSeconds = new Dictionary<string, int>(StringComparer.Ordinal);
        var secHasTiming = new Dictionary<string, bool>(StringComparer.Ordinal);
        var sectionOrder = new List<string>();
        var anyTiming = false;

        foreach (var attempt in attempts)
        {
            foreach (var rec in attempt.Questions)
            {
                if (rec.SecondsSpent is { } sp)
                {
                    anyTiming = true;
                }

                if (rec.IsCorrect is null) continue;        // only graded count
                var title = string.IsNullOrWhiteSpace(rec.SectionTitle)
                    ? null : rec.SectionTitle!.Trim();
                if (title is null) continue;                // no section -> skip

                if (!secGraded.ContainsKey(title))
                {
                    secGraded[title] = 0; secCorrect[title] = 0;
                    secSeconds[title] = 0; secHasTiming[title] = false;
                    sectionOrder.Add(title);
                }
                secGraded[title]++;
                if (rec.IsCorrect == true) secCorrect[title]++;
                if (rec.SecondsSpent is { } s)
                {
                    secSeconds[title] += s;
                    secHasTiming[title] = true;
                }
            }
        }

        var sections = sectionOrder
            .Select(t => new SectionPerformance(
                t, secGraded[t], secCorrect[t],
                secHasTiming[t] ? secSeconds[t] : (int?)null))
            .OrderBy(s => s.Accuracy)          // worst first
            .ThenByDescending(s => s.Graded)
            .ThenBy(s => s.Title, StringComparer.Ordinal)
            .ToList();

        var passFraction = passPercentage is { } pp ? pp / 100.0 : (double?)null;
        var weakSections = passFraction is { } pf
            ? sections.Where(s => s.Accuracy < pf).ToList()
            : new List<SectionPerformance>();

        var trend = byTime.Where(a => a.Percentage is not null)
                          .Select(a => a.Percentage!.Value)
                          .ToList();

        var projection = passPercentage is { } passPct
            ? ProjectToPass(trend, passPct, WeakQuestionCount(hardest, passPct))
            : PassProjection.None;

        return new QuizStatistics
        {
            AttemptCount = attempts.Count,
            GradedAttemptCount = graded.Count,
            AveragePercentage = pcts.Count > 0 ? pcts.Average() : null,
            BestPercentage = pcts.Count > 0 ? pcts.Max() : null,
            LatestPercentage = byTime[^1].Percentage,
            PassCount = passCount,
            FailCount = failCount,
            AverageElapsedSeconds = avgElapsed,
            Hardest = hardest,
            PercentageTrend = trend,
            Sections = sections,
            WeakSections = weakSections,
            Projection = projection,
            HasTimingData = anyTiming,
        };
    }

    /// <summary>Count of questions whose miss rate puts them below the pass mark
    /// -- a proxy for "how many weak questions" feeding the study-time estimate.</summary>
    private static int WeakQuestionCount(IReadOnlyList<QuestionDifficulty> hardest, double passPct)
    {
        var passFraction = passPct / 100.0;
        return hardest.Count(d => (1.0 - d.MissRate) < passFraction);
    }

    /// <summary>
    /// The blended time-to-pass projection. Mirrors tools/port/analytics_port.py:
    /// already-passing -> zeros; improving trend -> attempts from the slope (capped);
    /// flat/declining -> no attempt count; study minutes from the weak-question
    /// count scaled by the gap, shaved slightly when already improving.
    /// </summary>
    internal static PassProjection ProjectToPass(
        IReadOnlyList<double> trend, double passPct, int weakQuestionCount,
        double minutesPerQuestion = 3.0, int maxAttempts = 20)
    {
        if (trend.Count == 0) return PassProjection.None;

        var latest = trend[^1];
        if (latest >= passPct)
            return new PassProjection { AlreadyPassing = true, AttemptsToPass = 0, StudyMinutes = 0 };

        var gap = passPct - latest;
        var slope = Slope(trend);
        const double eps = 0.5;

        int? attempts = null;
        if (slope > eps)
            attempts = Math.Max(1, Math.Min((int)Math.Ceiling(gap / slope), maxAttempts));

        var gapFactor = 1.0 + (gap / 100.0);
        var minutes = weakQuestionCount * minutesPerQuestion * gapFactor;
        if (slope > eps) minutes *= 0.85;
        var studyMinutes = (int)Math.Round(minutes);
        if (weakQuestionCount > 0) studyMinutes = Math.Max(studyMinutes, 5);

        return new PassProjection
        {
            AlreadyPassing = false,
            AttemptsToPass = attempts,
            StudyMinutes = studyMinutes,
        };
    }

    /// <summary>Least-squares slope of the values against their index. 0 if &lt;2.</summary>
    private static double Slope(IReadOnlyList<double> ys)
    {
        var n = ys.Count;
        if (n < 2) return 0.0;
        double mx = (n - 1) / 2.0;
        double my = 0; for (int i = 0; i < n; i++) my += ys[i]; my /= n;
        double num = 0, den = 0;
        for (int i = 0; i < n; i++)
        {
            var dx = i - mx;
            num += dx * (ys[i] - my);
            den += dx * dx;
        }
        return den == 0 ? 0.0 : num / den;
    }
}
