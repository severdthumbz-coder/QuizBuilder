namespace QuizBuilder.Core.Services;

/// <summary>
/// Type-as-you-go symbol substitution: when the text just before the caret ends
/// with a known shortcut ("(R)"), replace it with its symbol ("®"). Pure and
/// WPF-free so it is testable and lives in Core; the App layer calls it on each
/// TextBox change and applies the returned caret.
///
/// Proven first in tools/port/auto_replace_port.py. Three rules it guarantees:
/// it fires ONLY on the shortcut immediately before the caret (never rewrites
/// text the user has moved past), the LONGEST matching shortcut wins, and the
/// returned caret sits right after the inserted symbol.
/// </summary>
public static class AutoReplace
{
    /// <summary>The outcome of a replacement: the new text and where the caret
    /// goes. Null-returning <see cref="Apply"/> means nothing fired.</summary>
    public readonly record struct Result(string Text, int Caret);

    /// <summary>
    /// If the text immediately before <paramref name="caret"/> ends with one of
    /// <paramref name="pairs"/>' shortcuts, returns the text with that shortcut
    /// replaced and the new caret; otherwise null. <paramref name="caret"/> is a
    /// 0-based offset (WPF TextBox.CaretIndex). Matching is case-sensitive.
    /// </summary>
    public static Result? Apply(string text, int caret, IReadOnlyDictionary<string, string> pairs)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pairs);

        if (caret < 0 || caret > text.Length || pairs.Count == 0) return null;

        var before = text.AsSpan(0, caret);

        // Longest matching shortcut wins. Scan all keys, keep the longest whose
        // text is a suffix of `before`. The pair count is tiny (a handful), so a
        // linear scan is fine and avoids sorting allocations on every keystroke.
        string? best = null;
        foreach (var shortcut in pairs.Keys)
        {
            if (shortcut.Length == 0) continue;
            if (best is not null && shortcut.Length <= best.Length) continue;
            if (before.EndsWith(shortcut)) best = shortcut;
        }

        if (best is null) return null;

        var replacement = pairs[best];
        var start = caret - best.Length;
        var newText = string.Concat(text.AsSpan(0, start), replacement, text.AsSpan(caret));
        var newCaret = start + replacement.Length;
        return new Result(newText, newCaret);
    }
}
