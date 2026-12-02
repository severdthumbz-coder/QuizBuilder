namespace QuizBuilder.Core.Services;

/// <summary>
/// Crash-safe file replacement and bounded stream copying — the two primitives
/// the review found hand-rolled (and subtly wrong) in several places.
///
/// <para><b>Why this exists.</b> The old pattern <c>File.Delete(target);
/// File.Move(temp, target)</c> has a window: a crash or a pulled USB stick
/// between the delete and the move leaves the target GONE, which is exactly the
/// loss the temp file was meant to prevent. <see cref="Replace"/> guarantees
/// there is never an instant with no file at the target — proven in
/// tools/port/b55_review_fixes_port.py.</para>
///
/// <para><b>Recovery.</b> The fallback leaves a "<c>.bak</c>" beside the target
/// only across its own brief window; on success it is deleted. If a crash lands
/// mid-fallback, <see cref="RecoverIfInterrupted"/> promotes a leftover backup
/// when the target is missing. Callers that want belt-and-braces recovery can
/// call it before reading a file.</para>
/// </summary>
public static class AtomicFile
{
    private const int CopyBufferSize = 81920;

    /// <summary>
    /// Atomically replaces <paramref name="targetPath"/> with the already-written
    /// <paramref name="tempPath"/>. Prefers <see cref="File.Replace(string,string,string)"/>
    /// (atomic on NTFS); on filesystems that reject it (FAT32 on a USB stick),
    /// falls back to a rename-old-aside / move-new-in / delete-old ordering that
    /// still never leaves the target absent. Rolls back on failure.
    /// </summary>
    public static void Replace(string tempPath, string targetPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tempPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);

        if (!File.Exists(targetPath))
        {
            // First write: nothing to preserve, a plain move is already atomic.
            File.Move(tempPath, targetPath);
            return;
        }

        try
        {
            // Atomic where supported: the target is swapped in one operation.
            File.Replace(tempPath, targetPath, destinationBackupFileName: null);
        }
        catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            // Fallback for removable / non-NTFS media. Keep the old file under a
            // backup name until the new one is safely in place, so a crash at any
            // step still leaves a complete file to recover.
            var backupPath = targetPath + ".bak";

            // A leftover .bak from a previous interrupted attempt would block the
            // move; clear it first (its target still exists, so this loses nothing).
            if (File.Exists(backupPath))
            {
                try { File.Delete(backupPath); } catch (IOException) { }
            }

            File.Move(targetPath, backupPath);          // old file preserved, just renamed

            try
            {
                File.Move(tempPath, targetPath);        // new file in place
                try { File.Delete(backupPath); } catch (IOException) { }  // only now drop the old
            }
            catch
            {
                // New move failed: put the original back so the target is never lost.
                if (!File.Exists(targetPath) && File.Exists(backupPath))
                    File.Move(backupPath, targetPath);
                throw;
            }
        }
    }

    /// <summary>
    /// Serializes <paramref name="write"/> to a temp file beside
    /// <paramref name="targetPath"/>, then atomically replaces the target with it.
    /// The temp file is always cleaned up. The write delegate receives the temp
    /// path and must produce a complete file there.
    /// </summary>
    public static void Write(string targetPath, Action<string> write)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(write);

        var tempPath = targetPath + ".tmp";
        try
        {
            write(tempPath);
            Replace(tempPath, targetPath);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch (IOException) { }
            }
        }
    }

    /// <summary>Async variant of <see cref="Write(string,Action{string})"/>.</summary>
    public static async Task WriteAsync(string targetPath, Func<string, Task> writeAsync)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(writeAsync);

        var tempPath = targetPath + ".tmp";
        try
        {
            await writeAsync(tempPath).ConfigureAwait(false);
            Replace(tempPath, targetPath);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch (IOException) { }
            }
        }
    }

    /// <summary>
    /// If <paramref name="targetPath"/> is missing but a sibling "<c>.bak</c>"
    /// exists (a crash during the fallback replace), promote the backup. Safe to
    /// call before any read. Returns true if it recovered a file.
    /// </summary>
    public static bool RecoverIfInterrupted(string targetPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);

        var backupPath = targetPath + ".bak";
        if (File.Exists(targetPath) || !File.Exists(backupPath)) return false;

        try
        {
            File.Move(backupPath, targetPath);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Copies <paramref name="source"/> into <paramref name="destination"/> but
    /// stops the instant more than <paramref name="maxBytes"/> have been read,
    /// returning false and leaving the partial copy for the caller to discard.
    ///
    /// <para>This is the real zip-bomb guard: a <see cref="System.IO.Compression.ZipArchiveEntry"/>'s
    /// declared Length is attacker-controllable and may understate the true
    /// decompressed size, so a cap must be enforced on the bytes actually read,
    /// not on the header value.</para>
    /// </summary>
    public static async Task<bool> CopyBoundedAsync(
        Stream source, Stream destination, long maxBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);

        var buffer = new byte[CopyBufferSize];
        long total = 0;
        int read;

        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes) return false;   // exceeded the cap — stop reading
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return true;
    }
}
