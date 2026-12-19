namespace QuizBuilder.Core.Services;

/// <summary>
/// A named add-on word list for the offline spell-checker — a "dictionary pack"
/// (Legal &amp; Real Estate, Math, …). It only adds words the base dictionary
/// would otherwise flag; it never removes or re-spells anything. Packs are the
/// mechanism behind "download/add dictionaries": a bundled pack is embedded in
/// the app, a user-imported pack is read from a file, and both become one of
/// these. Words are matched case-insensitively (see
/// <see cref="CompositeSpellDictionary"/>), so the surface forms here are kept
/// only for display/round-tripping.
/// </summary>
public sealed class WordListPack
{
    public WordListPack(string id, string name, IReadOnlyCollection<string> words, bool isBuiltIn)
    {
        Id = id;
        Name = name;
        Words = words;
        IsBuiltIn = isBuiltIn;
    }

    /// <summary>Stable identifier used to remember the enabled/disabled state
    /// (a built-in slug like "legal-real-estate", or "imported:&lt;filename&gt;").</summary>
    public string Id { get; }

    /// <summary>Human-readable name shown in Settings.</summary>
    public string Name { get; }

    /// <summary>The extra words, as their original surface forms.</summary>
    public IReadOnlyCollection<string> Words { get; }

    /// <summary>True for a pack shipped with the app (can be toggled, not removed);
    /// false for a user-imported one (can be toggled and removed).</summary>
    public bool IsBuiltIn { get; }

    public int WordCount => Words.Count;
}
