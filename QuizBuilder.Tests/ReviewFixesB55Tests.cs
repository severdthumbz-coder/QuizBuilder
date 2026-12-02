using System.IO.Compression;
using System.Text;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Models;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// The b55 code-review fixes. Logic was modelled in
/// tools/port/b55_review_fixes_port.py first; these pin it through the real C#.
/// </summary>
public class ReviewFixesB55Tests
{
    private static readonly QuizGrader Grader = new();

    private static CompiledQuiz Compile(QuizSettings settings, params Question[] questions)
    {
        var doc = new QuizDocument { Title = "T" };
        var section = new Section { Title = "S" };
        foreach (var q in questions) section.Questions.Add(q);
        doc.Sections.Add(section);
        doc.SectionDisplayOrder.Add(section.Id);
        return new QuizCompiler().Compile(doc, settings, seed: 1);
    }

    private static AttemptResult Grade(CompiledQuiz quiz, QuizSettings settings, params QuestionAnswer[] answers)
    {
        var compiled = quiz.Sections.SelectMany(s => s.Questions).ToList();
        var map = new Dictionary<CompiledQuestion, QuestionAnswer>();
        for (var i = 0; i < compiled.Count && i < answers.Length; i++)
            map[compiled[i]] = answers[i];
        return Grader.Grade(quiz, map, settings, TimeSpan.FromMinutes(1), false);
    }

    // ----- F1: matching denominator excludes a blank Right ----------------- //

    [Fact]
    public void MatchingWithBlankRightIsStillWinnable()
    {
        var settings = new QuizSettings { RandomizeAnswerOrder = false };
        var q = new MatchingQuestion { Prompt = "Match", Points = 2 };
        q.Pairs.Add(new MatchPair { Left = "France", Right = "Paris" });
        q.Pairs.Add(new MatchPair { Left = "Japan", Right = "Tokyo" });
        q.Pairs.Add(new MatchPair { Left = "Oops", Right = "   " });   // blank Right: unanswerable

        var quiz = Compile(settings, q);

        var answer = new QuestionAnswer();
        answer.MatchAnswers[0] = "Paris";
        answer.MatchAnswers[1] = "Tokyo";

        var result = Grade(quiz, settings, answer);

        // Both answerable pairs correct -> full marks, despite the blank pair.
        Assert.Equal(2.0, result.ScoredPoints, 3);
        Assert.Equal(100.0, result.Percentage!.Value, 3);
    }

    [Fact]
    public void MatchingAllBlankRightScoresZero()
    {
        var settings = new QuizSettings { RandomizeAnswerOrder = false };
        var q = new MatchingQuestion { Prompt = "Match", Points = 2 };
        q.Pairs.Add(new MatchPair { Left = "a", Right = "" });
        q.Pairs.Add(new MatchPair { Left = "b", Right = "  " });

        var quiz = Compile(settings, q);
        var result = Grade(quiz, settings, new QuestionAnswer());

        Assert.Equal(0.0, result.ScoredPoints, 3);
    }

    // ----- F3: safe short-answer normalization ----------------------------- //

    private static ShortAnswerQuestion ShortAnswer(bool caseSensitive, params string[] accepted)
    {
        var q = new ShortAnswerQuestion { Prompt = "?", Points = 1, CaseSensitive = caseSensitive };
        foreach (var a in accepted) q.AcceptedAnswers.Add(a);
        return q;
    }

    [Fact]
    public void ShortAnswerAcceptsCombiningAccentEquivalent()
    {
        var settings = new QuizSettings();
        var quiz = Compile(settings, ShortAnswer(false, "café"));     // precomposed é

        var answer = new QuestionAnswer { TextAnswer = "café" };      // e + combining acute
        Assert.Equal(1.0, Grade(quiz, settings, answer).ScoredPoints, 3);
    }

    [Fact]
    public void ShortAnswerCollapsesInternalWhitespace()
    {
        var settings = new QuizSettings();
        var quiz = Compile(settings, ShortAnswer(false, "New York"));

        var answer = new QuestionAnswer { TextAnswer = "New    York" };
        Assert.Equal(1.0, Grade(quiz, settings, answer).ScoredPoints, 3);
    }

    [Fact]
    public void ShortAnswerStillHonorsCaseSensitivity()
    {
        var settings = new QuizSettings();

        var sensitive = Compile(settings, ShortAnswer(true, "Paris"));
        Assert.Equal(0.0, Grade(sensitive, settings, new QuestionAnswer { TextAnswer = "paris" }).ScoredPoints, 3);

        var insensitive = Compile(settings, ShortAnswer(false, "Paris"));
        Assert.Equal(1.0, Grade(insensitive, settings, new QuestionAnswer { TextAnswer = "paris" }).ScoredPoints, 3);
    }

    [Fact]
    public void NormalizationNeverMatchesAGenuinelyWrongAnswer()
    {
        var settings = new QuizSettings();
        var quiz = Compile(settings, ShortAnswer(false, "Paris"));

        Assert.Equal(0.0, Grade(quiz, settings, new QuestionAnswer { TextAnswer = "London" }).ScoredPoints, 3);
        Assert.Equal(0.0, Grade(quiz, settings, new QuestionAnswer { TextAnswer = "   " }).ScoredPoints, 3);
    }

    // ----- C1 / C2: AtomicFile -------------------------------------------- //

    [Fact]
    public void AtomicWriteReplacesExistingFileContents()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(dir, "data.txt");
            File.WriteAllText(path, "OLD");

            AtomicFile.Write(path, tmp => File.WriteAllText(tmp, "NEW"));

            Assert.Equal("NEW", File.ReadAllText(path));
            Assert.False(File.Exists(path + ".tmp"));   // temp cleaned up
            Assert.False(File.Exists(path + ".bak"));   // backup cleaned up
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AtomicWriteCreatesANewFile()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(dir, "fresh.txt");
            AtomicFile.Write(path, tmp => File.WriteAllText(tmp, "HELLO"));
            Assert.Equal("HELLO", File.ReadAllText(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AtomicWriteLeavesOriginalIntactWhenWriteThrows()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(dir, "data.txt");
            File.WriteAllText(path, "ORIGINAL");

            Assert.Throws<InvalidOperationException>(() =>
                AtomicFile.Write(path, tmp =>
                {
                    File.WriteAllText(tmp, "PARTIAL");
                    throw new InvalidOperationException("boom");
                }));

            // The original must be untouched, and no temp left behind.
            Assert.Equal("ORIGINAL", File.ReadAllText(path));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void RecoverIfInterruptedPromotesABackupWhenTargetMissing()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(dir, "data.txt");
            File.WriteAllText(path + ".bak", "RECOVERED");   // simulate a crash mid-fallback

            var recovered = AtomicFile.RecoverIfInterrupted(path);

            Assert.True(recovered);
            Assert.Equal("RECOVERED", File.ReadAllText(path));
            Assert.False(File.Exists(path + ".bak"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void RecoverIfInterruptedDoesNothingWhenTargetExists()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(dir, "data.txt");
            File.WriteAllText(path, "LIVE");
            File.WriteAllText(path + ".bak", "STALE");

            Assert.False(AtomicFile.RecoverIfInterrupted(path));
            Assert.Equal("LIVE", File.ReadAllText(path));   // live file untouched
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task CopyBoundedStopsPastTheCap()
    {
        using var source = new MemoryStream(new byte[5000]);
        using var dest = new MemoryStream();

        var ok = await AtomicFile.CopyBoundedAsync(source, dest, maxBytes: 1000);

        Assert.False(ok);                      // exceeded the cap
        Assert.True(dest.Length <= 1000 + 81920);  // stopped promptly (within one buffer)
    }

    [Fact]
    public async Task CopyBoundedAllowsWithinCap()
    {
        using var source = new MemoryStream(new byte[500]);
        using var dest = new MemoryStream();

        var ok = await AtomicFile.CopyBoundedAsync(source, dest, maxBytes: 1000);

        Assert.True(ok);
        Assert.Equal(500, dest.Length);
    }

    // ----- C1: a zip-bomb .qbx entry is skipped, not materialized ---------- //

    [Fact]
    public async Task PackageLoadSkipsAnEntryThatInflatesBeyondTheCap()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var qbxPath = Path.Combine(dir, "bomb.qbx");

            // Build a minimal valid .qbx by hand, then add an images/ entry that
            // is highly compressible and larger than the 64 MiB cap (65 MiB of
            // zeros deflates to a few KB). The loader must skip it with a warning,
            // not read it into memory.
            using (var fs = new FileStream(qbxPath, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "manifest.json",
                    "{\"formatVersion\":3,\"appVersion\":\"0.0.0\",\"savedUtc\":\"2026-12-02T00:00:00+00:00\"}");
                WriteEntry(zip, "quiz.json",
                    "{\"title\":\"Bomb\",\"description\":\"\",\"sections\":[],\"sectionDisplayOrder\":[],\"studyCards\":[]}");

                var entry = zip.CreateEntry("images/huge.png", CompressionLevel.Optimal);
                using var es = entry.Open();
                var chunk = new byte[1024 * 1024];        // 1 MiB of zeros
                for (var i = 0; i < 65; i++)               // 65 MiB total > 64 MiB cap
                    es.Write(chunk, 0, chunk.Length);
            }

            var svc = new QuizPackageService();
            var result = await svc.LoadAsync(qbxPath);

            // The quiz still loads; the oversized image is skipped with a warning.
            Assert.NotNull(result.Document);
            Assert.Contains(result.Warnings, w => w.Contains("oversized", StringComparison.OrdinalIgnoreCase));
            Assert.Null(svc.GetImage("images/huge.png"));
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        s.Write(bytes, 0, bytes.Length);
    }

    // ----- round-trip through AtomicFile-based .qbx save ------------------- //

    [Fact]
    public async Task PackageSaveThenLoadRoundTrips()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(dir, "quiz.qbx");
            var doc = new QuizDocument { Title = "Round Trip" };
            var section = new Section { Title = "S" };
            section.Questions.Add(new ShortAnswerQuestion { Prompt = "Q" });
            doc.Sections.Add(section);
            doc.SectionDisplayOrder.Add(section.Id);

            var svc = new QuizPackageService();
            await svc.SaveAsync(doc, path);

            // Saving over an existing file must also work (exercises the replace).
            await svc.SaveAsync(doc, path);

            var loaded = await new QuizPackageService().LoadAsync(path);
            Assert.Equal("Round Trip", loaded.Document.Title);
            Assert.False(File.Exists(path + ".tmp"));
            Assert.False(File.Exists(path + ".bak"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
