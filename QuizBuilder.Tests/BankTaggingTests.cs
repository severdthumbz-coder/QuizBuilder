using System.Collections.Generic;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// Pure tag/difficulty logic for the question bank. Mirrors
/// tools/port/bank_tags_port.py so the migration and filter rules stay pinned.
/// </summary>
public class BankTaggingTests
{
    [Fact]
    public void NormaliseTrimsDropsBlanksAndDedupes()
    {
        var got = BankTagging.NormaliseTags(new[] { " Math ", "math", "", null, "Algebra" });
        Assert.Equal(new[] { "Math", "Algebra" }, got);
    }

    [Fact]
    public void MigrateSeedsFromCategoryWhenNoTags()
    {
        Assert.Equal(new[] { "Chapter 3" }, BankTagging.Migrate(new List<string>(), "Chapter 3"));
    }

    [Fact]
    public void MigrateKeepsExistingTagsAndIgnoresLegacyCategory()
    {
        Assert.Equal(new[] { "A", "B" }, BankTagging.Migrate(new[] { "A", "B" }, "Chapter 3"));
    }

    [Fact]
    public void MigrateEmptyWhenNothing()
    {
        Assert.Empty(BankTagging.Migrate(new List<string>(), null));
        Assert.Empty(BankTagging.Migrate(new List<string>(), "   "));
    }

    [Theory]
    [InlineData("math", BankDifficulty.Unspecified, true)]   // tag hit, any difficulty
    [InlineData("history", BankDifficulty.Unspecified, false)] // tag miss
    [InlineData(null, BankDifficulty.Hard, true)]            // any tag, difficulty hit
    [InlineData(null, BankDifficulty.Easy, false)]           // any tag, difficulty miss
    [InlineData("math", BankDifficulty.Hard, true)]          // both and
    [InlineData("math", BankDifficulty.Easy, false)]         // tag ok, difficulty no
    public void MatchesFilterAndsTagAndDifficulty(string? tagFilter, BankDifficulty diffFilter, bool expected)
    {
        var entryTags = new[] { "Math", "Hard" };
        Assert.Equal(expected, BankTagging.MatchesFilter(entryTags, BankDifficulty.Hard, tagFilter, diffFilter));
    }

    [Fact]
    public void DistinctTagsSortedCaseInsensitive()
    {
        var lists = new List<IReadOnlyList<string>>
        {
            new[] { "Math", "algebra" },
            new[] { "MATH", "Geometry" },
        };
        Assert.Equal(new[] { "algebra", "Geometry", "Math" }, BankTagging.DistinctTags(lists));
    }
}
