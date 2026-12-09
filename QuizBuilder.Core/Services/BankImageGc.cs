namespace QuizBuilder.Core.Services;

/// <summary>
/// Pure reference/garbage-collection logic for the question-bank image sidecar.
/// The bank is a flat JSON file; its images live in a sidecar folder,
/// content-addressed by hash (identical bytes → same path → stored once). When
/// an entry drops or replaces its image, the old sidecar file may be deletable —
/// but only if no OTHER entry still references the same path. Proven in
/// tools/port/bank_image_gc_port.py.
/// </summary>
public static class BankImageGc
{
    /// <summary>The distinct, non-empty image paths still referenced by entries.</summary>
    public static HashSet<string> ReferencedFiles(IEnumerable<string?> entryImagePaths)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in entryImagePaths)
            if (!string.IsNullOrEmpty(p))
                set.Add(p);
        return set;
    }

    /// <summary>
    /// Sidecar files present on disk that no entry references — safe to delete.
    /// Sorted for determinism. A referenced path with no file on disk yet (the
    /// just-written ordering case) is simply not in the disk set, so it is never
    /// treated as an orphan.
    /// </summary>
    public static List<string> Orphans(
        IEnumerable<string> filesOnDisk,
        IEnumerable<string?> entryImagePaths)
    {
        var referenced = ReferencedFiles(entryImagePaths);
        return filesOnDisk
            .Where(f => !referenced.Contains(f))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
    }
}
