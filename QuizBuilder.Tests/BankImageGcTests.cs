using System.Collections.Generic;
using System.Linq;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// Pure reference/GC logic for the question-bank image sidecar. Mirrors
/// tools/port/bank_image_gc_port.py.
/// </summary>
public class BankImageGcTests
{
    [Fact]
    public void ReferencedFilesDropsNullsAndDedupes()
    {
        var got = BankImageGc.ReferencedFiles(new[] { "a.png", null, "b.png", "a.png" });
        Assert.Equal(new[] { "a.png", "b.png" }, got.OrderBy(x => x));
    }

    [Fact]
    public void OrphanAfterRemove()
    {
        var orphans = BankImageGc.Orphans(new[] { "a.png", "b.png" }, new[] { "a.png" });
        Assert.Equal(new[] { "b.png" }, orphans);
    }

    [Fact]
    public void SharedImageIsNotOrphaned()
    {
        var orphans = BankImageGc.Orphans(new[] { "x.png" }, new[] { "x.png", "x.png" });
        Assert.Empty(orphans);
    }

    [Fact]
    public void AllOrphanedWhenNothingReferenced()
    {
        var orphans = BankImageGc.Orphans(new[] { "a.png", "b.png" }, new string?[] { null });
        Assert.Equal(new[] { "a.png", "b.png" }, orphans);
    }

    [Fact]
    public void ReferencedButAbsentFileIsNotAnOrphanAndDoesNotThrow()
    {
        var orphans = BankImageGc.Orphans(new[] { "a.png" }, new[] { "a.png", "c.png" });
        Assert.Empty(orphans);
    }

    [Fact]
    public void EmptyDisk()
    {
        Assert.Empty(BankImageGc.Orphans(new string[0], new[] { "a.png" }));
    }
}
