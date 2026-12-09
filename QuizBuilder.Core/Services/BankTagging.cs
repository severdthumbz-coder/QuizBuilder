namespace QuizBuilder.Core.Services;

/// <summary>
/// Difficulty of a banked question. <see cref="Unspecified"/> is the default and
/// also means "any" when used as a filter, so existing entries (which have no
/// difficulty) read as unspecified and match every difficulty filter.
/// </summary>
public enum BankDifficulty
{
    Unspecified = 0,
    Easy = 1,
    Medium = 2,
    Hard = 3,
}

/// <summary>
/// Pure tag/difficulty logic for the question bank, shared by the service and
/// covered by tests. Proven in tools/port/bank_tags_port.py. Framework-free:
/// strings and lists in, strings and lists out.
/// </summary>
public static class BankTagging
{
    /// <summary>
    /// Trim, drop blank, de-duplicate case-insensitively, preserving first-seen
    /// order and the original casing of the first occurrence.
    /// </summary>
    public static List<string> NormaliseTags(IEnumerable<string?>? raw)
    {
        var outList = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (raw is null) return outList;

        foreach (var t in raw)
        {
            var s = t?.Trim();
            if (string.IsNullOrEmpty(s)) continue;
            if (seen.Add(s)) outList.Add(s);
        }

        return outList;
    }

    /// <summary>
    /// The effective tag list for an entry: its stored tags if any, else its
    /// legacy single <paramref name="category"/> promoted to the first tag, else
    /// empty. Never double-migrates — an entry that already has tags ignores the
    /// legacy category. Always returns normalised tags.
    /// </summary>
    public static List<string> Migrate(IEnumerable<string?>? tags, string? category)
    {
        var normalised = NormaliseTags(tags);
        if (normalised.Count > 0) return normalised;

        if (!string.IsNullOrWhiteSpace(category))
            return NormaliseTags(new[] { category });

        return new List<string>();
    }

    /// <summary>
    /// Whether an entry passes a (tag, difficulty) filter. A null/blank tag
    /// filter means "any tag"; a null or <see cref="BankDifficulty.Unspecified"/>
    /// difficulty filter means "any difficulty". Both present are AND-ed.
    /// </summary>
    public static bool MatchesFilter(
        IReadOnlyList<string> entryTags,
        BankDifficulty entryDifficulty,
        string? tagFilter,
        BankDifficulty difficultyFilter)
    {
        if (!string.IsNullOrWhiteSpace(tagFilter))
        {
            var needle = tagFilter.Trim();
            var hit = entryTags.Any(t => string.Equals(t, needle, StringComparison.OrdinalIgnoreCase));
            if (!hit) return false;
        }

        if (difficultyFilter != BankDifficulty.Unspecified && entryDifficulty != difficultyFilter)
            return false;

        return true;
    }

    /// <summary>
    /// The distinct tags across a set of entries, sorted case-insensitively,
    /// keeping the original casing of the first occurrence. For the filter list.
    /// </summary>
    public static List<string> DistinctTags(IEnumerable<IReadOnlyList<string>> entryTagLists)
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var tags in entryTagLists)
            foreach (var t in tags)
                if (!seen.ContainsKey(t))
                    seen[t] = t;

        return seen.Values.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
