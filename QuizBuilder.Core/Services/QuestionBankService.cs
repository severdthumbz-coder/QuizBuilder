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

    private readonly string _path;
    private List<BankEntry> _entries = new();

    public QuestionBankService(string? overrideDirectory = null)
    {
        _path = Path.Combine(overrideDirectory ?? AppContext.BaseDirectory, FileName);
    }

    public event EventHandler? BankChanged;

    public IReadOnlyList<BankEntry> All() =>
        _entries.OrderByDescending(e => e.AddedUtc).ToList();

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

    public void Remove(Guid entryId)
    {
        if (_entries.RemoveAll(e => e.Id == entryId) > 0)
        {
            Persist();
            BankChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Load()
    {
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
        try
        {
            var json = JsonSerializer.Serialize(_entries, SettingsService.JsonOptions);

            File.WriteAllText(_path, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A failed save loses the change, not the app.
        }
    }
}
