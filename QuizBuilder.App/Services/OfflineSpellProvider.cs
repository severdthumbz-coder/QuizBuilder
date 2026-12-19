using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.Services;

/// <summary>
/// The offline spelling reviewer: the first <see cref="ITextReviewProvider"/>.
/// Composes Core's <see cref="SpellReviewEngine"/> (tokenization, exclusions,
/// de-dup — all tested) with the App-only <see cref="HunspellDictionary"/> and
/// the persisted <see cref="SpellIgnoreListStore"/>. A future AI grammar
/// provider is a second implementation of the same interface, selected in
/// settings; the review UI depends only on <see cref="ITextReviewProvider"/>.
/// </summary>
public sealed class OfflineSpellProvider : ITextReviewProvider
{
    private readonly ISpellDictionary _baseDictionary;
    private readonly SpellIgnoreListStore _ignoreList;
    private readonly DictionaryPackStore _packs;

    public OfflineSpellProvider(
        ISpellDictionary dictionary,
        SpellIgnoreListStore ignoreList,
        DictionaryPackStore packs)
    {
        _baseDictionary = dictionary ?? throw new ArgumentNullException(nameof(dictionary));
        _ignoreList = ignoreList ?? throw new ArgumentNullException(nameof(ignoreList));
        _packs = packs ?? throw new ArgumentNullException(nameof(packs));
    }

    public string DisplayName => "Spelling (offline)";

    public IReadOnlyList<TextIssue> Review(IReadOnlyList<TextField> fields)
    {
        // Compose the dictionary fresh per review so toggling a pack in Settings
        // takes effect immediately, with no restart. Building the composite is
        // cheap (a flattened word set); when no pack is enabled it's just the
        // base dictionary's behaviour, unchanged from before this feature.
        var dictionary = new CompositeSpellDictionary(_baseDictionary, _packs.EnabledPacks());
        var engine = new SpellReviewEngine(dictionary);
        return engine.Review(fields, _ignoreList.GetWords());
    }
}
