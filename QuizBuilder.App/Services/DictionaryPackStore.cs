using System.IO;
using System.Reflection;
using System.Text.Json;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.Services;

/// <summary>
/// Discovers and manages the offline spell-checker's add-on dictionary packs,
/// and remembers which are enabled. Two sources:
///  - BUILT-IN packs embedded in this assembly under
///    Resources/Dictionaries/Packs/*.txt (Legal &amp; Real Estate, Math, …),
///    discovered by enumerating manifest resource names so adding a .txt needs
///    no code change;
///  - IMPORTED packs: .txt word lists the user adds, copied into a
///    "Dictionaries" folder beside settings.json so they ride the portable
///    install, and parsed on load.
///
/// <para>
/// Enabled-pack ids live in <c>AppSettings.Extra</c> under a namespaced key,
/// exactly like <see cref="SpellIgnoreListStore"/> — desktop-local, no .qbx or
/// schema change. By default the built-in packs are OFF (the base dictionary is
/// unchanged until the user opts in). The spelling provider asks this store for
/// the enabled packs and builds a <see cref="CompositeSpellDictionary"/> over
/// the Hunspell base. Parsing/union logic is Core and tested; this class is the
/// thin IO/discovery adapter.
/// </para>
/// </summary>
public sealed class DictionaryPackStore
{
    private const string EnabledKey = "spellcheck.enabledPacks";
    private const string PackResourcePrefix = "QuizBuilder.App.Resources.Dictionaries.Packs.";
    private const string ImportedPrefix = "imported:";

    private readonly ISettingsService _settings;
    private readonly string _importDir;

    public DictionaryPackStore(ISettingsService settings, string? importDirectory = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _importDir = importDirectory
            ?? Path.Combine(AppContext.BaseDirectory, "Dictionaries");
    }

    /// <summary>Every pack available (built-in first, then imported), regardless
    /// of enabled state — for the Settings list.</summary>
    public IReadOnlyList<WordListPack> AllPacks()
    {
        var packs = new List<WordListPack>();
        packs.AddRange(LoadBuiltInPacks());
        packs.AddRange(LoadImportedPacks());
        return packs;
    }

    /// <summary>The packs the user has turned on, as word lists for the composite
    /// dictionary. Unknown ids in the saved set are ignored (a pack file removed
    /// since).</summary>
    public IReadOnlyList<WordListPack> EnabledPacks()
    {
        var on = EnabledIds();
        return AllPacks().Where(p => on.Contains(p.Id)).ToList();
    }

    public bool IsEnabled(string packId) => EnabledIds().Contains(packId);

    /// <summary>Turns a pack on or off and persists. Returns true if changed.</summary>
    public bool SetEnabled(string packId, bool enabled)
    {
        var ids = EnabledIds();
        var changed = enabled ? ids.Add(packId) : ids.Remove(packId);
        if (changed) PersistEnabled(ids);
        return changed;
    }

    /// <summary>
    /// Imports a .txt word-list pack from <paramref name="sourcePath"/> into the
    /// Dictionaries folder and enables it. Returns the imported pack. Throws
    /// <see cref="IOException"/> on a copy failure, which the caller surfaces.
    /// </summary>
    public WordListPack Import(string sourcePath)
    {
        Directory.CreateDirectory(_importDir);

        var fileName = Path.GetFileName(sourcePath);
        var dest = Path.Combine(_importDir, fileName);
        File.Copy(sourcePath, dest, overwrite: true);

        var pack = ReadImportedPack(dest);
        SetEnabled(pack.Id, true);
        return pack;
    }

    /// <summary>Removes an imported pack (file + enabled state). Built-in packs
    /// cannot be removed, only disabled. Returns true if a file was deleted.</summary>
    public bool RemoveImported(string packId)
    {
        if (!packId.StartsWith(ImportedPrefix, StringComparison.Ordinal))
            return false;

        SetEnabled(packId, false);

        var fileName = packId[ImportedPrefix.Length..];
        var path = Path.Combine(_importDir, fileName);
        try
        {
            if (File.Exists(path)) { File.Delete(path); return true; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Leave the enabled-state off even if the file won't delete.
        }
        return false;
    }

    // --- built-in (embedded) ------------------------------------------------

    private static IEnumerable<WordListPack> LoadBuiltInPacks()
    {
        var asm = typeof(DictionaryPackStore).Assembly;
        foreach (var res in asm.GetManifestResourceNames())
        {
            if (!res.StartsWith(PackResourcePrefix, StringComparison.Ordinal)) continue;
            if (!res.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;

            using var stream = asm.GetManifestResourceStream(res);
            if (stream is null) continue;
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd();

            // slug = the file base name without extension, lower-cased.
            var fileBase = res[PackResourcePrefix.Length..];
            if (fileBase.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                fileBase = fileBase[..^4];
            var slug = fileBase.ToLowerInvariant();

            var (name, words) = WordListPackParser.Parse(text, fileBase);
            yield return new WordListPack(slug, name, words, isBuiltIn: true);
        }
    }

    // --- imported (files) ---------------------------------------------------

    private IEnumerable<WordListPack> LoadImportedPacks()
    {
        if (!Directory.Exists(_importDir)) yield break;

        string[] files;
        try { files = Directory.GetFiles(_importDir, "*.txt"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }

        foreach (var path in files)
        {
            WordListPack? pack = null;
            try { pack = ReadImportedPack(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (pack is not null) yield return pack;
        }
    }

    private static WordListPack ReadImportedPack(string path)
    {
        var fileName = Path.GetFileName(path);
        var text = File.ReadAllText(path);
        var (name, words) = WordListPackParser.Parse(text, Path.GetFileNameWithoutExtension(fileName));
        return new WordListPack(ImportedPrefix + fileName, name, words, isBuiltIn: false);
    }

    // --- enabled-state persistence (AppSettings.Extra) ----------------------

    private HashSet<string> EnabledIds()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (_settings.Current.Extra.TryGetValue(EnabledKey, out var json) && !string.IsNullOrWhiteSpace(json))
        {
            try
            {
                foreach (var id in JsonSerializer.Deserialize<List<string>>(json) ?? new())
                    set.Add(id);
            }
            catch (JsonException) { /* corrupt value -> none enabled */ }
        }
        return set;
    }

    private void PersistEnabled(HashSet<string> ids)
    {
        _settings.Current.Extra[EnabledKey] = JsonSerializer.Serialize(ids.ToList());
        _settings.Save();
    }
}
