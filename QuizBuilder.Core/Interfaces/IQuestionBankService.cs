using QuizBuilder.Core.Models;
using QuizBuilder.Core.Services;

namespace QuizBuilder.Core.Interfaces;

/// <summary>
/// One question kept in the reusable bank. The bank is a pool an author draws
/// from across quizzes: a stored question is copied into a quiz, never moved, so
/// the same question can seed many quizzes and editing it in one quiz leaves the
/// bank copy untouched.
/// </summary>
public sealed class BankEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The question, stored with the same $kind discriminator as a .qbx.</summary>
    public Question Question { get; set; } = default!;

    /// <summary>
    /// Legacy single free-text grouping. Superseded by <see cref="Tags"/> as of
    /// b78; kept on the model only so older question-bank.json files still
    /// deserialize. On load the service migrates a non-empty Category into Tags
    /// (when Tags is empty) and then stops writing it, so new files carry Tags
    /// alone. Do not read this for filtering — use Tags.
    /// </summary>
    public string? Category { get; set; }

    /// <summary>
    /// Free-text tags for organising and filtering the bank. An entry matches a
    /// tag filter if it carries that tag (case-insensitive). Replaces the single
    /// Category; migrated from it for old files. Normalised (trimmed, de-duped)
    /// by the service on the way in.
    /// </summary>
    public List<string> Tags { get; set; } = new();

    /// <summary>
    /// Optional difficulty. <see cref="BankDifficulty.Unspecified"/> (the
    /// default, and what old entries deserialize as) means "not set" and matches
    /// any difficulty filter.
    /// </summary>
    public BankDifficulty Difficulty { get; set; } = BankDifficulty.Unspecified;

    /// <summary>
    /// Optional image for this bank entry, as a path within the bank's sidecar
    /// image store (e.g. "question-bank-images/3f2a....png"). Null when no image
    /// is attached. Distinct from <see cref="QuizBuilder.Core.Models.Question.ImageRelativePath"/>,
    /// which is a path inside a quiz's .qbx package — a bank entry has no package,
    /// so its image lives in the sidecar and is copied into the package when the
    /// entry is pulled into a quiz. Nullable with a null default so files written
    /// before b79 load unchanged.
    /// </summary>
    public string? ImageRelativePath { get; set; }

    public DateTimeOffset AddedUtc { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Stores the reusable question bank in question-bank.json beside the exe,
/// mirroring the other local stores (history, paused attempts, settings).
/// </summary>
public interface IQuestionBankService
{
    /// <summary>Every stored question, newest first.</summary>
    IReadOnlyList<BankEntry> All();

    /// <summary>The distinct tags in use, sorted, for the filter list. Excludes blanks.</summary>
    IReadOnlyList<string> Tags();

    /// <summary>
    /// Stores a copy of a question in the bank and returns the new entry. The
    /// question is cloned on the way in, so later edits to the caller's copy do
    /// not reach the bank. Tags are normalised (trimmed, de-duped); difficulty
    /// defaults to Unspecified.
    /// </summary>
    BankEntry Add(Question question, IEnumerable<string?>? tags = null,
                  BankDifficulty difficulty = BankDifficulty.Unspecified);

    /// <summary>Replaces an entry's tags (normalised on the way in).</summary>
    void SetTags(Guid entryId, IEnumerable<string?>? tags);

    /// <summary>Sets an entry's difficulty.</summary>
    void SetDifficulty(Guid entryId, BankDifficulty difficulty);

    /// <summary>
    /// Attaches an image to a bank entry. The bytes are written to the sidecar
    /// image store (question-bank-images/ beside question-bank.json),
    /// content-addressed by hash so identical images are stored once, and the
    /// entry's <see cref="BankEntry.ImageRelativePath"/> is set to point at it.
    /// Replacing an entry's image garbage-collects the old file if no other
    /// entry still references it. Returns the stored relative path.
    /// </summary>
    string SetImage(Guid entryId, byte[] imageBytes, string originalFileName);

    /// <summary>
    /// Removes an entry's image reference and deletes the sidecar file if no
    /// other entry references it.
    /// </summary>
    void ClearImage(Guid entryId);

    /// <summary>
    /// The bytes of a bank image by its sidecar-relative path, or null if the
    /// path is empty or the file is missing. Used to preview the image and to
    /// copy it into a quiz package when the entry is pulled into a quiz.
    /// </summary>
    byte[]? GetImage(string? relativePath);

    void Remove(Guid entryId);

    void Load();

    event EventHandler? BankChanged;
}
