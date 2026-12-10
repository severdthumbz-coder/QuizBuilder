using System;
using System.IO;
using System.Linq;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Models;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// The reusable question bank store. The invariants that matter: a stored
/// question is an independent copy (editing the source must not reach the bank),
/// entries round-trip to disk with their polymorphic type intact, tags and
/// difficulty drive filtering, and the legacy single Category migrates into tags
/// for files written before b78.
/// </summary>
public class QuestionBankServiceTests : IDisposable
{
    private readonly string _dir;

    public QuestionBankServiceTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "qb-bank-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static MultipleChoiceSingleQuestion Mc(string prompt = "Q")
    {
        var q = new MultipleChoiceSingleQuestion { Prompt = prompt, Points = 1 };
        q.Choices.Add(new Choice { Text = "a", IsCorrect = true });
        q.Choices.Add(new Choice { Text = "b" });
        return q;
    }

    [Fact]
    public void AddStoresACopyThatSurvivesReload()
    {
        var service = new QuestionBankService(_dir);
        service.Add(Mc("Capital of France?"), new[] { "Geography" }, BankDifficulty.Easy);

        var reloaded = new QuestionBankService(_dir);
        reloaded.Load();

        var entry = reloaded.All().Single();
        Assert.Equal(new[] { "Geography" }, entry.Tags);
        Assert.Equal(BankDifficulty.Easy, entry.Difficulty);
        Assert.IsType<MultipleChoiceSingleQuestion>(entry.Question);
        Assert.Equal("Capital of France?", entry.Question.Prompt);
    }

    [Fact]
    public void TheStoredQuestionIsIndependentOfTheSource()
    {
        var source = Mc("original");

        var service = new QuestionBankService(_dir);
        var entry = service.Add(source);

        source.Prompt = "changed";

        Assert.Equal("original", entry.Question.Prompt);
        Assert.NotEqual(source.Id, entry.Question.Id);
    }

    [Fact]
    public void BankEntryQuestionDropsItsPackageImagePath()
    {
        // The question's package-relative image path is cleared on the way in
        // (a bank entry's own image is a separate concern, stored in the sidecar
        // from b79). This keeps the cloned question self-consistent.
        var withImage = Mc();
        withImage.ImageRelativePath = "images/abc123.png";

        var service = new QuestionBankService(_dir);
        var entry = service.Add(withImage);

        Assert.Null(entry.Question.ImageRelativePath);
    }

    [Fact]
    public void PolymorphicTypesRoundTrip()
    {
        var service = new QuestionBankService(_dir);
        service.Add(Mc(), new[] { "A" });
        service.Add(new TrueFalseQuestion { Prompt = "T?", Points = 1, CorrectAnswer = true }, new[] { "B" });

        var essay = new EssayQuestion { Prompt = "Discuss", Points = 5 };
        service.Add(essay, new[] { "C" });

        var reloaded = new QuestionBankService(_dir);
        reloaded.Load();

        var types = reloaded.All().Select(e => e.Question.GetType()).ToList();
        Assert.Contains(typeof(MultipleChoiceSingleQuestion), types);
        Assert.Contains(typeof(TrueFalseQuestion), types);
        Assert.Contains(typeof(EssayQuestion), types);
    }

    [Fact]
    public void TagsAreDistinctSortedAndBlankFree()
    {
        var service = new QuestionBankService(_dir);
        service.Add(Mc(), new[] { "Geography", "Maps" });
        service.Add(Mc(), new[] { "algebra" });
        service.Add(Mc(), new[] { "GEOGRAPHY" });    // duplicate (case-insensitive)
        service.Add(Mc(), new string?[] { "   " });  // blank -> ignored
        service.Add(Mc());                           // none

        var tags = service.Tags();

        Assert.Equal(new[] { "algebra", "Geography", "Maps" }, tags);
    }

    [Fact]
    public void SetTagsReplacesAndNormalises()
    {
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc(), new[] { "old" });

        service.SetTags(entry.Id, new[] { " new ", "new", "Second" });

        Assert.Equal(new[] { "new", "Second" }, service.All().Single().Tags);
    }

    [Fact]
    public void SetDifficultyUpdatesInPlace()
    {
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc());

        service.SetDifficulty(entry.Id, BankDifficulty.Hard);

        Assert.Equal(BankDifficulty.Hard, service.All().Single().Difficulty);
    }

    [Fact]
    public void LegacyCategoryMigratesIntoTagsOnLoad()
    {
        // Simulate a pre-b78 file: an entry that has only a Category, no Tags.
        var legacy = """
        [
          {
            "id": "11111111-1111-1111-1111-111111111111",
            "question": { "$kind": "mc-single", "prompt": "Legacy?", "points": 1, "choices": [] },
            "category": "Chapter 7",
            "addedUtc": "2026-01-01T00:00:00+00:00"
          }
        ]
        """;
        File.WriteAllText(Path.Combine(_dir, "question-bank.json"), legacy);

        var service = new QuestionBankService(_dir);
        service.Load();

        var entry = service.All().Single();
        Assert.Equal(new[] { "Chapter 7" }, entry.Tags);
        Assert.Null(entry.Category); // retired after migration
    }

    [Fact]
    public void RemoveDeletesFromDiskToo()
    {
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc());
        service.Remove(entry.Id);

        Assert.Empty(service.All());

        var reloaded = new QuestionBankService(_dir);
        reloaded.Load();
        Assert.Empty(reloaded.All());
    }

    [Fact]
    public void AllIsNewestFirst()
    {
        var service = new QuestionBankService(_dir);
        var first = service.Add(Mc("first"));
        System.Threading.Thread.Sleep(5);
        var second = service.Add(Mc("second"));

        var all = service.All();
        Assert.Equal(second.Id, all[0].Id);
        Assert.Equal(first.Id, all[1].Id);
    }

    [Fact]
    public void LoadWithNoFileIsEmpty()
    {
        var service = new QuestionBankService(_dir);
        service.Load();
        Assert.Empty(service.All());
    }

    [Fact]
    public void AllReflectsAddsAndRemovesDespiteCaching()
    {
        // All() caches the sorted snapshot (b84 perf); the cache must invalidate
        // on every mutation or the list would go stale.
        var service = new QuestionBankService(_dir);
        Assert.Empty(service.All());          // caches empty

        var a = service.Add(Mc("a"));
        Assert.Single(service.All());         // cache rebuilt after Add

        service.Add(Mc("b"));
        Assert.Equal(2, service.All().Count); // and again

        service.Remove(a.Id);
        Assert.Single(service.All());         // and after Remove

        service.SetTags(service.All()[0].Id, new[] { "x" });
        Assert.Equal(new[] { "x" }, service.All()[0].Tags); // in-place edit visible too
    }

    // ---- images (b79) ----

    // A valid 8-byte PNG signature + a seed byte: all seeds sniff as PNG (so the
    // stored extension is content-derived), but different seeds hash differently.
    private static byte[] FakePng(byte seed) =>
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, seed };

    [Fact]
    public void SetImageStoresInSidecarAndRoundTrips()
    {
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc());

        var path = service.SetImage(entry.Id, FakePng(1), "diagram.png");

        Assert.StartsWith("question-bank-images/", path);
        Assert.EndsWith(".png", path);

        // The sidecar file exists on disk.
        var expectedDir = Path.Combine(_dir, "question-bank-images");
        Assert.True(Directory.EnumerateFiles(expectedDir).Any());

        // Reloading a fresh service sees the image reference and can read bytes.
        var reloaded = new QuestionBankService(_dir);
        reloaded.Load();
        var reEntry = reloaded.All().Single();
        Assert.Equal(path, reEntry.ImageRelativePath);
        Assert.Equal(FakePng(1), reloaded.GetImage(reEntry.ImageRelativePath));
    }

    [Fact]
    public void IdenticalImagesShareOneSidecarFile()
    {
        var service = new QuestionBankService(_dir);
        var a = service.Add(Mc("a"));
        var b = service.Add(Mc("b"));

        var pa = service.SetImage(a.Id, FakePng(7), "x.png");
        var pb = service.SetImage(b.Id, FakePng(7), "y.png"); // same bytes

        Assert.Equal(pa, pb); // content-addressed
        var dir = Path.Combine(_dir, "question-bank-images");
        Assert.Single(Directory.EnumerateFiles(dir));
    }

    [Fact]
    public void SameImageUnderDifferentUploadNamesDedupesToOneFile()
    {
        // b85 / review #5: the stored extension comes from the BYTES, not the
        // upload's filename, so the identical picture added once as .png and once
        // as .jpg lands in a single sidecar file — not two.
        var service = new QuestionBankService(_dir);
        var a = service.Add(Mc("a"));
        var b = service.Add(Mc("b"));

        var asPng = service.SetImage(a.Id, FakePng(42), "photo.png");
        var asJpg = service.SetImage(b.Id, FakePng(42), "photo.jpg"); // same bytes, different name

        Assert.Equal(asPng, asJpg);
        Assert.EndsWith(".png", asJpg);  // content wins: PNG bytes -> .png, despite the .jpg name
        var dir = Path.Combine(_dir, "question-bank-images");
        Assert.Single(Directory.EnumerateFiles(dir));
    }

    [Fact]
    public void UnrecognisedBytesFallBackToTheFilenameExtension()
    {
        // When the bytes match no known image signature, the filename extension
        // is still honoured (within SafeExtension's rules).
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc());

        var path = service.SetImage(entry.Id, new byte[] { 1, 2, 3, 4, 5, 6 }, "mystery.bmp");

        Assert.EndsWith(".bmp", path);
    }

    [Fact]
    public void ClearImageDeletesTheSidecarFileWhenUnreferenced()
    {
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc());
        var path = service.SetImage(entry.Id, FakePng(2), "p.png");

        service.ClearImage(entry.Id);

        Assert.Null(service.All().Single().ImageRelativePath);
        Assert.Null(service.GetImage(path));
        var dir = Path.Combine(_dir, "question-bank-images");
        Assert.False(Directory.Exists(dir) && Directory.EnumerateFiles(dir).Any());
    }

    [Fact]
    public void ClearImageKeepsAFileStillReferencedByAnotherEntry()
    {
        var service = new QuestionBankService(_dir);
        var a = service.Add(Mc("a"));
        var b = service.Add(Mc("b"));
        service.SetImage(a.Id, FakePng(9), "x.png");
        var shared = service.SetImage(b.Id, FakePng(9), "y.png"); // same bytes -> same file

        service.ClearImage(a.Id);

        // b still references it, so the file must survive and stay readable.
        Assert.Equal(shared, service.All().First(e => e.Id == b.Id).ImageRelativePath);
        Assert.Equal(FakePng(9), service.GetImage(shared));
    }

    [Fact]
    public void ReplacingAnImageGarbageCollectsTheOldUniqueFile()
    {
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc());
        var first = service.SetImage(entry.Id, FakePng(3), "a.png");
        var second = service.SetImage(entry.Id, FakePng(4), "b.png");

        Assert.NotEqual(first, second);
        Assert.Null(service.GetImage(first));        // old file gone
        Assert.Equal(FakePng(4), service.GetImage(second));
        var dir = Path.Combine(_dir, "question-bank-images");
        Assert.Single(Directory.EnumerateFiles(dir));
    }

    [Fact]
    public void RemovingAnEntryDeletesItsImage()
    {
        var service = new QuestionBankService(_dir);
        var entry = service.Add(Mc());
        var path = service.SetImage(entry.Id, FakePng(5), "p.png");

        service.Remove(entry.Id);

        Assert.Null(service.GetImage(path));
    }

    // ---- crash-safe persistence (b82) ----

    [Fact]
    public void LoadRecoversFromABackupLeftByAnInterruptedWrite()
    {
        // Simulate a crash during the atomic-replace fallback: the live file is
        // gone, but a sibling .bak holds the last good content. Load must heal it
        // rather than treating the bank as empty.
        var seed = new QuestionBankService(_dir);
        seed.Add(Mc("survives a crash"), new[] { "Important" });

        var live = Path.Combine(_dir, "question-bank.json");
        var bak = live + ".bak";
        File.Move(live, bak);          // target missing, .bak present
        Assert.False(File.Exists(live));

        var recovered = new QuestionBankService(_dir);
        recovered.Load();

        var entry = recovered.All().Single();
        Assert.Equal("survives a crash", entry.Question.Prompt);
        Assert.Equal(new[] { "Important" }, entry.Tags);
        Assert.True(File.Exists(live));   // promoted back into place
    }

    [Fact]
    public void AMidWriteLossOfTheTempNeverTouchesTheLiveFile()
    {
        // The live file must remain intact and parseable across saves — the
        // whole point of the atomic swap. (We can't force a real crash in a unit
        // test, but we can assert the live file is always complete after a save.)
        var service = new QuestionBankService(_dir);
        service.Add(Mc("one"));
        service.Add(Mc("two"));

        var live = Path.Combine(_dir, "question-bank.json");
        Assert.True(File.Exists(live));

        var reloaded = new QuestionBankService(_dir);
        reloaded.Load();
        Assert.Equal(2, reloaded.All().Count);

        // No stray temp left behind.
        Assert.False(File.Exists(live + ".tmp"));
    }
}
