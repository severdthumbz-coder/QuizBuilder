using System.Security.Cryptography;
using System.Text.Json;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Models;

namespace QuizBuilder.Core.Services;

/// <summary>
/// Stores the reusable question bank in question-bank.json beside the exe,
/// following the same shape as <see cref="AttemptHistoryService"/> and
/// <see cref="PausedAttemptService"/>: an in-memory list persisted on every
/// change, tolerant of a missing or corrupt file.
/// </summary>
public sealed class QuestionBankService : IQuestionBankService
{
    private const string FileName = "question-bank.json";

    /// <summary>
    /// Sidecar image folder beside question-bank.json. Prefix is stored in each
    /// entry's ImageRelativePath, mirroring the quiz package's "images/" scheme
    /// so the two are visibly parallel.
    /// </summary>
    private const string ImageDirectoryName = "question-bank-images";

    private readonly string _path;
    private readonly string _imageDir;
    private List<BankEntry> _entries = new();

    // Cached newest-first snapshot for All(), rebuilt lazily after any change.
    // All() is called several times per bank refresh; re-sorting the whole list
    // each time is wasted work once the bank is large. Invalidated by
    // InvalidateCache() wherever _entries or an entry's order-key could change.
    private IReadOnlyList<BankEntry>? _sortedCache;

    public QuestionBankService(string? overrideDirectory = null)
    {
        var dir = overrideDirectory ?? AppContext.BaseDirectory;
        _path = Path.Combine(dir, FileName);
        _imageDir = Path.Combine(dir, ImageDirectoryName);
    }

    public event EventHandler? BankChanged;

    public IReadOnlyList<BankEntry> All() =>
        _sortedCache ??= _entries.OrderByDescending(e => e.AddedUtc).ToList();

    /// <summary>Drop the All() snapshot after any change to the entry set.</summary>
    private void InvalidateCache() => _sortedCache = null;

    public IReadOnlyList<string> Tags() =>
        BankTagging.DistinctTags(_entries.Select(e => (IReadOnlyList<string>)e.Tags));

    public BankEntry Add(Question question, IEnumerable<string?>? tags = null,
                         BankDifficulty difficulty = BankDifficulty.Unspecified)
    {
        ArgumentNullException.ThrowIfNull(question);

        // Clone on the way in so the bank owns an independent copy. Clone() also
        // mints a fresh question id, and images are dropped by not carrying a
        // package: ImageRelativePath rides along on the clone but points at a
        // package the bank does not have, so it is cleared here. (A bank entry's
        // image, from b79, is stored separately in the sidecar and attached via
        // SetImage, not carried on the question's package path.)
        var stored = question.Clone();
        stored.ImageRelativePath = null;

        var entry = new BankEntry
        {
            Question = stored,
            Tags = BankTagging.NormaliseTags(tags),
            Difficulty = difficulty,
        };

        _entries.Add(entry);
        Persist();
        BankChanged?.Invoke(this, EventArgs.Empty);

        return entry;
    }

    public void SetTags(Guid entryId, IEnumerable<string?>? tags)
    {
        var entry = _entries.FirstOrDefault(e => e.Id == entryId);
        if (entry is null) return;

        entry.Tags = BankTagging.NormaliseTags(tags);
        entry.Category = null; // legacy field retired once the entry is edited
        Persist();
        BankChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetDifficulty(Guid entryId, BankDifficulty difficulty)
    {
        var entry = _entries.FirstOrDefault(e => e.Id == entryId);
        if (entry is null) return;

        entry.Difficulty = difficulty;
        Persist();
        BankChanged?.Invoke(this, EventArgs.Empty);
    }

    public string SetImage(Guid entryId, byte[] imageBytes, string originalFileName)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);
        if (imageBytes.Length == 0)
            throw new ArgumentException("Image is empty.", nameof(imageBytes));

        var entry = _entries.FirstOrDefault(e => e.Id == entryId)
            ?? throw new InvalidOperationException($"No bank entry with id {entryId}.");

        // Content-addressed exactly like the quiz package: SHA-256, first 32 hex
        // chars + original extension, under the sidecar prefix. Identical bytes
        // reuse the same file, so the same picture on many entries is stored once.
        var hash = Convert.ToHexString(SHA256.HashData(imageBytes)).ToLowerInvariant();
        // Prefer the format sniffed from the bytes over the upload's filename, so
        // the same picture added once as .png and once as .jpg maps to ONE
        // sidecar file (content-addressed on hash AND a content-derived extension)
        // rather than two identical files. Fall back to the filename only when
        // the bytes don't match a known signature. Mirrors
        // tools/port/image_sniff_port.py.
        var extension = SniffImageExtension(imageBytes) ?? SafeExtension(originalFileName);
        var relativePath = $"{ImageDirectoryName}/{hash[..32]}{extension}";

        try
        {
            Directory.CreateDirectory(_imageDir);
            var full = FullImagePath(relativePath);
            // Write only if absent — content-addressed, so same path == same bytes.
            if (!File.Exists(full))
                File.WriteAllBytes(full, imageBytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Couldn't store the image; leave the entry's image unchanged.
            throw new InvalidOperationException("Could not write the bank image.", ex);
        }

        var previous = entry.ImageRelativePath;
        entry.ImageRelativePath = relativePath;

        // The old file may now be unreferenced (unless another entry shares it).
        if (!string.IsNullOrEmpty(previous) && previous != relativePath)
            CollectOrphanImages();

        Persist();
        BankChanged?.Invoke(this, EventArgs.Empty);
        return relativePath;
    }

    public void ClearImage(Guid entryId)
    {
        var entry = _entries.FirstOrDefault(e => e.Id == entryId);
        if (entry is null || string.IsNullOrEmpty(entry.ImageRelativePath)) return;

        entry.ImageRelativePath = null;
        CollectOrphanImages();

        Persist();
        BankChanged?.Invoke(this, EventArgs.Empty);
    }

    public byte[]? GetImage(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath)) return null;

        try
        {
            var full = FullImagePath(relativePath);
            return File.Exists(full) ? File.ReadAllBytes(full) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Remove(Guid entryId)
    {
        if (_entries.RemoveAll(e => e.Id == entryId) > 0)
        {
            CollectOrphanImages();
            Persist();
            BankChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Deletes sidecar image files no entry references any more. Best-effort:
    /// a file that won't delete is left in place rather than failing the edit.
    /// Uses the pure <see cref="BankImageGc"/> rules.
    /// </summary>
    private void CollectOrphanImages()
    {
        if (!Directory.Exists(_imageDir)) return;

        List<string> onDisk;
        try
        {
            onDisk = Directory.EnumerateFiles(_imageDir)
                .Select(f => $"{ImageDirectoryName}/{Path.GetFileName(f)}")
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        var orphans = BankImageGc.Orphans(onDisk, _entries.Select(e => e.ImageRelativePath));
        foreach (var rel in orphans)
        {
            try { File.Delete(FullImagePath(rel)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* leave it */ }
        }
    }

    /// <summary>Maps a sidecar-relative path to an absolute path, guarding against
    /// path traversal: only the bare file name under the image dir is honoured.</summary>
    private string FullImagePath(string relativePath)
    {
        var name = Path.GetFileName(relativePath); // strips any directory parts
        return Path.Combine(_imageDir, name);
    }

    private static string SafeExtension(string originalFileName)
    {
        var ext = Path.GetExtension(originalFileName);
        if (string.IsNullOrEmpty(ext)) return ".png";

        // Only letters/digits after the dot, lower-cased, capped — never a path.
        var cleaned = new string(ext.Skip(1).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return cleaned.Length is > 0 and <= 5 ? "." + cleaned : ".png";
    }

    /// <summary>
    /// The image format inferred from the leading bytes, or null when they match
    /// no known signature (caller then falls back to the filename). Deciding the
    /// stored extension from content — not the upload's name — means the same
    /// image can't land twice under two names. Mirrors
    /// tools/port/image_sniff_port.py; covered by BankImageSniffTests.
    /// </summary>
    private static string? SniffImageExtension(byte[] b)
    {
        var n = b.Length;

        if (n >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47
                   && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A)
            return ".png";

        if (n >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
            return ".jpg";

        if (n >= 6 && b[0] == (byte)'G' && b[1] == (byte)'I' && b[2] == (byte)'F'
                   && b[3] == (byte)'8' && (b[4] == (byte)'7' || b[4] == (byte)'9') && b[5] == (byte)'a')
            return ".gif";

        if (n >= 2 && b[0] == (byte)'B' && b[1] == (byte)'M')
            return ".bmp";

        // WEBP is a RIFF container whose form type at bytes 8..11 is "WEBP";
        // a RIFF that is a .wav etc. must NOT be taken for an image.
        if (n >= 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F'
                    && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P')
            return ".webp";

        return null;
    }

    public void Load()
    {
        InvalidateCache();

        // Heal a backup left by a crash during an atomic replace's fallback path
        // (the target would be missing with a .bak beside it).
        AtomicFile.RecoverIfInterrupted(_path);

        if (!File.Exists(_path))
        {
            _entries = new List<BankEntry>();
            return;
        }

        try
        {
            var json = File.ReadAllText(_path);

            _entries = JsonSerializer.Deserialize<List<BankEntry>>(json, SettingsService.JsonOptions)
                       ?? new List<BankEntry>();

            // Migrate the legacy single Category into Tags for any entry written
            // before b78. Idempotent: an entry that already has tags keeps them
            // and its stale Category is cleared, so this converges and new saves
            // carry Tags alone. Mirrors tools/port/bank_tags_port.py:migrate.
            foreach (var entry in _entries)
            {
                entry.Tags = BankTagging.Migrate(entry.Tags, entry.Category);
                entry.Category = null;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // A corrupt or unreadable bank should not stop the app; start empty.
            _entries = new List<BankEntry>();
        }
    }

    private void Persist()
    {
        // Any change routes through here, so this is the one place guaranteed to
        // run after a mutation -- drop the All() snapshot so the next read rebuilds.
        InvalidateCache();

        try
        {
            var json = JsonSerializer.Serialize(_entries, SettingsService.JsonOptions);

            // Crash-safe: write a temp file then atomically swap it in, so a
            // crash or pulled drive mid-write can't truncate the live bank to
            // nothing (which Load would then read as empty, losing everything).
            AtomicFile.Write(_path, tmp => File.WriteAllText(tmp, json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A failed save loses the change, not the app.
        }
    }
}
