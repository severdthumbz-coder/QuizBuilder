using QuizBuilder.Core.Interfaces;

namespace QuizBuilder.Core.Services;

/// <summary>
/// One match from GrammarBot's /v2/check response (which mirrors the
/// LanguageTool API): an offset/length span, a message, and ordered replacement
/// candidates. Plain data so the mapping is testable without any HTTP.
/// </summary>
public sealed class GrammarBotMatch
{
    public int Offset { get; set; }
    public int Length { get; set; }
    public string? Message { get; set; }
    public IReadOnlyList<string> Replacements { get; set; } = Array.Empty<string>();
}

/// <summary>
/// Maps GrammarBot matches for a single field onto the app's anchored
/// <see cref="GrammarSuggestion"/> shape. Pure and transport-free: the App-layer
/// provider does the HTTP and JSON parse, then calls this. Proven in
/// tools/port/grammarbot_map_port.py.
/// </summary>
public static class GrammarBotMapper
{
    /// <summary>
    /// Turns one field's matches into suggestions anchored to
    /// <paramref name="fieldId"/>. A match is dropped when it has no replacement
    /// (nothing to apply) or its span falls outside <paramref name="text"/>
    /// (defensive — never emit a span the applier would reject).
    /// </summary>
    public static List<GrammarSuggestion> Map(int fieldId, string text, IEnumerable<GrammarBotMatch> matches)
    {
        var outList = new List<GrammarSuggestion>();
        if (text is null || matches is null) return outList;

        var n = text.Length;
        foreach (var m in matches)
        {
            if (m is null) continue;
            if (m.Offset < 0 || m.Length < 0 || m.Offset + m.Length > n) continue;

            var rewrite = m.Replacements?.FirstOrDefault();
            if (rewrite is null) continue;

            var original = text.Substring(m.Offset, m.Length);
            outList.Add(new GrammarSuggestion(
                fieldId, m.Offset, m.Length,
                original, rewrite, (m.Message ?? string.Empty).Trim()));
        }

        return outList;
    }
}
