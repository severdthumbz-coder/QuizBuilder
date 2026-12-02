using System.Globalization;
using System.Text.Json;
using QuizBuilder.Core.Interfaces;

namespace QuizBuilder.Core.Services;

/// <summary>
/// JSON-file implementation of <see cref="IStudyActivityStore"/>. Same shape as
/// <see cref="ReviewProgressStore"/>: load once, keep in memory, rewrite on
/// change, tolerate a corrupt file by starting fresh.
///
/// Days are stored as ISO strings ("yyyy-MM-dd"), a deliberate choice over
/// serialising <see cref="DateOnly"/> directly: a string date is unambiguous and
/// human-readable in the file, and cannot be misparsed by a future reader — the
/// same reasoning the attempt record applies to storing seconds rather than a
/// TimeSpan. The set is kept sorted and distinct.
/// </summary>
public sealed class StudyActivityStore : IStudyActivityStore
{
    private const string FileName = "study-activity.json";
    private const string DayFormat = "yyyy-MM-dd";

    private readonly string _path;
    private readonly object _gate = new();
    private SortedSet<string> _days = new(StringComparer.Ordinal);
    private bool _loaded;

    public StudyActivityStore(string? overrideDirectory = null)
    {
        _path = Path.Combine(overrideDirectory ?? AppContext.BaseDirectory, FileName);
    }

    public event EventHandler? ActivityChanged;

    public void RecordToday() => RecordDay(DateOnly.FromDateTime(DateTime.Now));

    public void RecordDay(DateOnly localDay)
    {
        var key = localDay.ToString(DayFormat, CultureInfo.InvariantCulture);

        bool added;
        lock (_gate)
        {
            EnsureLoaded();
            added = _days.Add(key);
            if (added) Persist();
        }

        if (added) ActivityChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<DateOnly> AllDays()
    {
        lock (_gate)
        {
            EnsureLoaded();
            var result = new List<DateOnly>(_days.Count);
            foreach (var s in _days)
            {
                if (DateOnly.TryParseExact(s, DayFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var d))
                    result.Add(d);
            }
            return result;
        }
    }

    public void Clear()
    {
        bool removed;
        lock (_gate)
        {
            EnsureLoaded();
            removed = _days.Count > 0;
            _days.Clear();
            if (removed) Persist();
        }

        if (removed) ActivityChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                var list = JsonSerializer.Deserialize<List<string>>(json, SettingsService.JsonOptions)
                           ?? new List<string>();

                _days = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var s in list)
                {
                    // Keep only well-formed dates; a stray line never corrupts the set.
                    if (!string.IsNullOrWhiteSpace(s)
                        && DateOnly.TryParseExact(s, DayFormat, CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out _))
                        _days.Add(s);
                }
            }
        }
        catch
        {
            // Corrupt or unreadable: start fresh, as the review store does. The
            // next RecordDay rewrites it cleanly.
            _days = new SortedSet<string>(StringComparer.Ordinal);
        }
    }

    private void Persist()
    {
        try
        {
            var json = JsonSerializer.Serialize(_days.ToList(), SettingsService.JsonOptions);
            // Atomic replace: a crash mid-write never leaves the activity log
            // truncated or absent.
            AtomicFile.Write(_path, tempPath => File.WriteAllText(tempPath, json));
        }
        catch
        {
            // Best-effort: a lost write just means a day might not count toward
            // the streak; it must never interrupt a study session.
        }
    }
}
