using System.Collections.Generic;
using System.Linq;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// Maps GrammarBot /v2/check matches onto anchored GrammarSuggestions. Mirrors
/// tools/port/grammarbot_map_port.py.
/// </summary>
public class GrammarBotMapperTests
{
    private static GrammarBotMatch M(int offset, int length, string message, params string[] replacements) =>
        new() { Offset = offset, Length = length, Message = message, Replacements = replacements };

    [Fact]
    public void MapsOffsetLengthMessageAndFirstReplacement()
    {
        const string text = "I beleive their coming";
        var matches = new[]
        {
            M(2, 7, "Spelling", "believe"),
            M(10, 5, "Did you mean they're?", "they're", "there"),
        };

        var result = GrammarBotMapper.Map(fieldId: 7, text, matches);

        Assert.Equal(2, result.Count);

        Assert.Equal(7, result[0].FieldId);
        Assert.Equal(2, result[0].Start);
        Assert.Equal(7, result[0].Length);
        Assert.Equal("beleive", result[0].Original);   // sliced from the text
        Assert.Equal("believe", result[0].Rewrite);
        Assert.Equal("Spelling", result[0].Explanation);

        Assert.Equal("their", result[1].Original);
        Assert.Equal("they're", result[1].Rewrite);     // first replacement wins
    }

    [Fact]
    public void DropsAMatchWithNoReplacement()
    {
        var result = GrammarBotMapper.Map(1, "abc", new[] { M(0, 1, "msg") });
        Assert.Empty(result);
    }

    [Fact]
    public void DropsAMatchWhoseSpanFallsOutsideTheText()
    {
        var result = GrammarBotMapper.Map(1, "abc", new[] { M(2, 5, "msg", "x") });
        Assert.Empty(result);
    }

    [Fact]
    public void HandlesEmptyAndNullInputs()
    {
        Assert.Empty(GrammarBotMapper.Map(1, "abc", new List<GrammarBotMatch>()));
        Assert.Empty(GrammarBotMapper.Map(1, "abc", null!));
        Assert.Empty(GrammarBotMapper.Map(1, null!, new[] { M(0, 1, "m", "y") }));
    }

    [Fact]
    public void TrimsTheExplanation()
    {
        var result = GrammarBotMapper.Map(1, "abc", new[] { M(0, 1, "  spaced  ", "x") });
        Assert.Equal("spaced", result.Single().Explanation);
    }
}
