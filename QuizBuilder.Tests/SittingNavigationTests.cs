using System.Collections.Generic;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// The shared resume/navigation decisions used by both take surfaces. Mirrors
/// tools/port/resume_nav_port.py so desktop and mobile can't drift and the
/// edge cases stay pinned.
/// </summary>
public class SittingNavigationTests
{
    [Fact]
    public void EmptyPaperOpensAtZero()
    {
        Assert.Equal(0, SittingNavigation.ResumeIndex(new bool[0]));
    }

    [Fact]
    public void FreshSittingOpensAtZero()
    {
        // Nothing answered -> start at the top, as a fresh sitting always has.
        Assert.Equal(0, SittingNavigation.ResumeIndex(new[] { false, false, false }));
    }

    [Fact]
    public void ResumeLandsOnFirstUnansweredAfterARun()
    {
        Assert.Equal(2, SittingNavigation.ResumeIndex(new[] { true, true, false, false }));
    }

    [Fact]
    public void ResumeLandsOnTheFirstGapNotTheLast()
    {
        // A gap earlier than later answers still wins -- resume at the earliest
        // unfinished question.
        Assert.Equal(1, SittingNavigation.ResumeIndex(new[] { true, false, true, false }));
    }

    [Fact]
    public void AllAnsweredOpensOnTheLastQuestion()
    {
        // Paused on the final screen, ready to submit: don't snap back to 0.
        Assert.Equal(2, SittingNavigation.ResumeIndex(new[] { true, true, true }));
    }

    [Fact]
    public void TheMotivatingLongQuizCase()
    {
        // 410 questions, answered through 250 -> resume at index 250, not 0.
        var answered = new List<bool>();
        for (var i = 0; i < 250; i++) answered.Add(true);
        for (var i = 0; i < 160; i++) answered.Add(false);

        Assert.Equal(250, SittingNavigation.ResumeIndex(answered));
    }

    [Theory]
    [InlineData(true, false, true)]    // default: allowed, no feedback
    [InlineData(false, false, false)]  // author locked it
    [InlineData(true, true, false)]    // immediate feedback overrides allow
    [InlineData(false, true, false)]   // both off
    public void BackNavigationGate(bool allow, bool instant, bool expected)
    {
        Assert.Equal(expected, SittingNavigation.BackNavigationEnabled(allow, instant));
    }

    [Fact]
    public void BackNavigationDefaultsOnInSettings()
    {
        Assert.True(new QuizSettings().AllowBackNavigation);
    }
}
