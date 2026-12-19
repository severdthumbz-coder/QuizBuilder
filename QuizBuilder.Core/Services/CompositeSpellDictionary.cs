using QuizBuilder.Core.Interfaces;

namespace QuizBuilder.Core.Services;

/// <summary>
/// An <see cref="ISpellDictionary"/> that layers enabled add-on packs on top of
/// a base dictionary. A word is known if the base knows it OR any enabled pack
/// contains it (case-insensitive). Suggestions always come from the base — a
/// pack only answers "is this also a correct word", never "what did you mean".
/// This is the seam that turns on domain dictionaries (Legal, Math, …) without
/// touching <see cref="SpellReviewEngine"/> or the Hunspell base. Pure Core and
/// unit-tested; proven in tools/port/dictionary_pack_port.py.
///
/// <para>
/// The enabled pack words are flattened into one normalized set at construction,
/// so lookups stay O(1) no matter how many packs are on. Rebuild the instance
/// (cheap) when the user toggles a pack.
/// </para>
/// </summary>
public sealed class CompositeSpellDictionary : ISpellDictionary
{
    private readonly ISpellDictionary _base;
    private readonly HashSet<string> _packWords;

    public CompositeSpellDictionary(ISpellDictionary baseDictionary, IEnumerable<WordListPack> enabledPacks)
    {
        _base = baseDictionary ?? throw new ArgumentNullException(nameof(baseDictionary));

        _packWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (enabledPacks is not null)
            foreach (var pack in enabledPacks)
                foreach (var w in pack.Words)
                {
                    var t = w?.Trim();
                    if (!string.IsNullOrEmpty(t))
                        _packWords.Add(t);
                }
    }

    public bool IsKnown(string word)
    {
        if (_base.IsKnown(word))
            return true;

        return _packWords.Contains(word?.Trim() ?? string.Empty);
    }

    public IReadOnlyList<string> Suggest(string word) => _base.Suggest(word);
}
