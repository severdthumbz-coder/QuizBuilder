using System.Text.Json;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;
using Xunit;

namespace QuizBuilder.Tests;

/// <summary>
/// The special-character features: the auto-replace tokenizer (proven first in
/// tools/port/auto_replace_port.py) and the EditorSettings defaults/delta model,
/// including that an older settings.json with no Editor block still loads.
/// </summary>
public class EditorSymbolsTests
{
    private static readonly Dictionary<string, string> Pairs = new(StringComparer.Ordinal)
    {
        ["(R)"] = "®",
        ["(C)"] = "©",
        ["(TM)"] = "™",
        ["(SM)"] = "℠",
        ["-->"] = "→",
        ["..."] = "…",
    };

    // ----- AutoReplace tokenizer ------------------------------------------ //

    [Fact]
    public void ReplacesRegisteredAtCaret()
    {
        var r = AutoReplace.Apply("Acme(R)", 7, Pairs);
        Assert.Equal(new AutoReplace.Result("Acme®", 5), r);
    }

    [Fact]
    public void ReplacesTrademark()
    {
        var r = AutoReplace.Apply("Widget(TM)", 10, Pairs);
        Assert.Equal(new AutoReplace.Result("Widget™", 7), r);
    }

    [Fact]
    public void LongestShortcutWins()
    {
        var pairs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["<3"] = "♥",
            ["<<3"] = "♡",
        };
        var r = AutoReplace.Apply("a<<3", 4, pairs);
        Assert.Equal(new AutoReplace.Result("a♡", 2), r);
    }

    [Fact]
    public void DoesNotFireWhenCaretIsNotAfterTheShortcut()
    {
        Assert.Null(AutoReplace.Apply("Acme(R) more", 12, Pairs));   // caret past it
        Assert.Null(AutoReplace.Apply("Acme(R)", 4, Pairs));          // caret before it
    }

    [Fact]
    public void FiresInsideLargerText()
    {
        var r = AutoReplace.Apply("see (C) now", 7, Pairs);
        Assert.Equal(new AutoReplace.Result("see © now", 5), r);
    }

    [Fact]
    public void IsCaseSensitive()
    {
        Assert.Null(AutoReplace.Apply("x(r)", 4, Pairs));   // only "(R)" is in this map
    }

    [Fact]
    public void NoPairsIsNoOp()
    {
        Assert.Null(AutoReplace.Apply("Acme(R)", 7, new Dictionary<string, string>()));
    }

    [Fact]
    public void CaretBoundsAreRespected()
    {
        Assert.Null(AutoReplace.Apply("(R)", 0, Pairs));
        Assert.Null(AutoReplace.Apply("(R)", 99, Pairs));
    }

    [Fact]
    public void CaretMathHandlesGrowAndShrink()
    {
        var shrink = AutoReplace.Apply("Acme(R)", 7, new Dictionary<string, string> { ["(R)"] = "®" });
        Assert.Equal(new AutoReplace.Result("Acme®", 5), shrink);

        var grow = AutoReplace.Apply("x->", 3, new Dictionary<string, string> { ["->"] = "==>" });
        Assert.Equal(new AutoReplace.Result("x==>", 4), grow);
    }

    // ----- EditorSettings defaults + delta --------------------------------- //

    [Fact]
    public void FreshSettingsExposeTheDefaults()
    {
        var e = new EditorSettings();
        Assert.Contains("®", e.EffectiveSymbols());   // ®
        Assert.True(e.EffectiveAutoReplace().ContainsKey("(R)"));
        Assert.True(e.AutoReplaceEnabled);
    }

    [Fact]
    public void CustomSymbolIsAppendedAndRemovedDefaultIsDropped()
    {
        var e = new EditorSettings();
        e.CustomSymbols.Add("❄");                 // ❄ a custom one
        e.RemovedDefaultSymbols.Add("¼");         // drop ¼

        var symbols = e.EffectiveSymbols();
        Assert.Contains("❄", symbols);
        Assert.DoesNotContain("¼", symbols);
        Assert.Contains("®", symbols);            // other defaults remain
    }

    [Fact]
    public void CustomAutoReplaceOverridesADefaultAndDisabledIsDropped()
    {
        var e = new EditorSettings();
        e.CustomAutoReplace["(R)"] = "Ⓡ";          // override (R) -> Ⓡ
        e.DisabledDefaultShortcuts.Add("...");          // disable the ellipsis one

        var map = e.EffectiveAutoReplace();
        Assert.Equal("Ⓡ", map["(R)"]);             // custom wins
        Assert.False(map.ContainsKey("..."));           // disabled default gone
        Assert.True(map.ContainsKey("(TM)"));           // others remain
    }

    [Fact]
    public void EffectiveSymbolsAreDistinct()
    {
        var e = new EditorSettings();
        e.CustomSymbols.Add("®");                  // same as a default ®
        var symbols = e.EffectiveSymbols();
        Assert.Equal(symbols.Count, symbols.Distinct().Count());
    }

    // ----- Persistence: legacy settings without the Editor block ----------- //

    [Fact]
    public void SettingsWithoutEditorBlockStillLoadAndGetDefaults()
    {
        // An older settings.json (camelCase, as the serializer writes) with no
        // "editor" property must deserialize, with Editor defaulted (not null).
        const string json = """
            { "version": 1, "theme": { "activeThemeId": "academic" } }
            """;

        var settings = JsonSerializer.Deserialize<AppSettings>(json, SettingsService.JsonOptions);

        Assert.NotNull(settings);
        Assert.NotNull(settings!.Editor);
        Assert.True(settings.Editor.AutoReplaceEnabled);
        Assert.Contains("™", settings.Editor.EffectiveSymbols());   // ™
    }

    [Fact]
    public void EditorSettingsRoundTripThroughJson()
    {
        var settings = new AppSettings();
        settings.Editor.CustomSymbols.Add("❄");
        settings.Editor.CustomAutoReplace["(HR)"] = "❤";
        settings.Editor.AutoReplaceEnabled = false;

        var json = JsonSerializer.Serialize(settings, SettingsService.JsonOptions);
        var back = JsonSerializer.Deserialize<AppSettings>(json, SettingsService.JsonOptions);

        Assert.NotNull(back);
        Assert.False(back!.Editor.AutoReplaceEnabled);
        Assert.Contains("❄", back.Editor.CustomSymbols);
        Assert.Equal("❤", back.Editor.CustomAutoReplace["(HR)"]);
    }
}
