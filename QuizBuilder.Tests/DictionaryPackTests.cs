using System.Collections.Generic;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// Add-on dictionary packs: parsing a .txt pack and layering enabled packs over
/// a base dictionary. Mirrors tools/port/dictionary_pack_port.py.
/// </summary>
public class DictionaryPackTests
{
    private sealed class FakeBase : ISpellDictionary
    {
        private readonly HashSet<string> _words;
        public FakeBase(params string[] words) =>
            _words = new HashSet<string>(words, System.StringComparer.OrdinalIgnoreCase);
        public bool IsKnown(string word) => _words.Contains(word?.Trim() ?? "");
        public IReadOnlyList<string> Suggest(string word) => new[] { "suggestion-for-" + word };
    }

    [Fact]
    public void ParseReadsNameHeaderAndDedupesCaseInsensitively()
    {
        var text = "# name: Legal & Real Estate\n# a comment\n\nescheat\nEstoppel\nlis pendens\n  servient \nESCHEAT\n";
        var (name, words) = WordListPackParser.Parse(text, "fallback");

        Assert.Equal("Legal & Real Estate", name);
        Assert.Equal(new[] { "escheat", "Estoppel", "lis pendens", "servient" }, words);
    }

    [Fact]
    public void ParseUsesFallbackNameWhenNoHeader()
    {
        var (name, words) = WordListPackParser.Parse("alpha\nbeta", "my-file");
        Assert.Equal("my-file", name);
        Assert.Equal(new[] { "alpha", "beta" }, words);
    }

    [Fact]
    public void ParseOfBlankOrCommentOnlyIsEmptyNotAnError()
    {
        Assert.Empty(WordListPackParser.Parse("# just a note\n\n   \n", "x").Words);
        Assert.Empty(WordListPackParser.Parse(null, "x").Words);
    }

    [Fact]
    public void CompositeKnowsBaseWords()
    {
        var dict = new CompositeSpellDictionary(new FakeBase("house", "value"), System.Array.Empty<WordListPack>());
        Assert.True(dict.IsKnown("House"));
        Assert.False(dict.IsKnown("escheat"));
    }

    [Fact]
    public void CompositeKnowsEnabledPackWordsCaseInsensitively()
    {
        var legal = new WordListPack("legal", "Legal", new[] { "escheat", "Estoppel" }, isBuiltIn: true);
        var dict = new CompositeSpellDictionary(new FakeBase("house"), new[] { legal });

        Assert.True(dict.IsKnown("ESCHEAT"));
        Assert.True(dict.IsKnown("estoppel"));
        Assert.True(dict.IsKnown("house"));
        Assert.False(dict.IsKnown("hypotenuse"));
    }

    [Fact]
    public void CompositeOnlyCountsThePacksItWasGiven()
    {
        var math = new WordListPack("math", "Math", new[] { "hypotenuse" }, isBuiltIn: true);
        var withMath = new CompositeSpellDictionary(new FakeBase(), new[] { math });
        var without = new CompositeSpellDictionary(new FakeBase(), System.Array.Empty<WordListPack>());

        Assert.True(withMath.IsKnown("hypotenuse"));
        Assert.False(without.IsKnown("hypotenuse"));
    }

    [Fact]
    public void SuggestionsComeFromTheBaseOnly()
    {
        var legal = new WordListPack("legal", "Legal", new[] { "escheat" }, isBuiltIn: true);
        var dict = new CompositeSpellDictionary(new FakeBase("house"), new[] { legal });
        Assert.Equal(new[] { "suggestion-for-hous" }, dict.Suggest("hous"));
    }
}
