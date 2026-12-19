namespace QuizBuilder.Core.Services;

/// <summary>
/// Parses a simple word-list pack file: one word per line; blank lines ignored;
/// lines beginning with '#' are comments, except a "# name: &lt;name&gt;" header
/// that sets the pack's display name. Words are de-duplicated case-insensitively
/// (first surface form kept). Deliberately NOT the full Hunspell .dic/.aff
/// format — a flat list is what authors can create and edit by hand, and it is
/// all a "these words are also correct" pack needs. Proven in
/// tools/port/dictionary_pack_port.py.
/// </summary>
public static class WordListPackParser
{
    /// <summary>
    /// Parses pack text into (name, words). <paramref name="fallbackName"/> is
    /// used when the file has no "# name:" header (e.g. the imported file's base
    /// name). The result is always valid — an empty or comment-only file yields
    /// a pack with no words, never an error.
    /// </summary>
    public static (string Name, List<string> Words) Parse(string? text, string fallbackName)
    {
        var name = fallbackName;
        var words = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrEmpty(text))
            return (name, words);

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith('#'))
            {
                var body = line[1..].Trim();
                if (body.StartsWith("name:", StringComparison.OrdinalIgnoreCase))
                {
                    var n = body[5..].Trim();
                    if (n.Length > 0) name = n;
                }
                continue;
            }

            if (seen.Add(line))
                words.Add(line);
        }

        return (name, words);
    }
}
