using System.Windows;
using System.Windows.Controls;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.Controls;

/// <summary>
/// Attaches two editor conveniences to a TextBox via one attached property:
///
///   - Type-as-you-go auto-replace: "(R)" becomes "®" etc., using the user's
///     effective shortcut list from settings. The substitution itself is the
///     pure <see cref="AutoReplace"/> service (proven in a port); this class is
///     only the WPF glue -- hook TextChanged, apply, move the caret.
///   - Focus tracking: records the most recently focused assisted TextBox, so an
///     "insert symbol" palette elsewhere in the view can insert into the field
///     the user was last editing.
///
/// Settings are read through a static provider set once at startup, because an
/// attached property set in XAML cannot take a constructor dependency. The
/// provider returns the live AppSettings each time, so toggling auto-replace or
/// editing the list takes effect immediately with no rewiring.
/// </summary>
public static class EditorTextAssist
{
    /// <summary>Set by App startup: returns the live editor settings, or null
    /// before startup has wired it (in which case assist is inert).</summary>
    public static Func<EditorSettings?>? SettingsProvider { get; set; }

    /// <summary>The TextBox most recently focused among assisted ones, for the
    /// palette to target. Cleared when that box is unloaded.</summary>
    public static TextBox? LastFocused { get; private set; }

    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(EditorTextAssist),
            new PropertyMetadata(false, OnEnabledChanged));

    public static void SetEnabled(DependencyObject o, bool value) => o.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject o) => (bool)o.GetValue(EnabledProperty);

    // Guards re-entrancy: our own text/caret write raises TextChanged again.
    // A single static flag is safe: every read/write here runs synchronously on
    // the UI thread, and the suppressed window is one synchronous block.
    private static bool _suppress;

    private static void OnEnabledChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not TextBox box) return;

        if ((bool)e.NewValue)
        {
            box.TextChanged += OnTextChanged;
            box.GotKeyboardFocus += OnGotFocus;
            box.Unloaded += OnUnloaded;
        }
        else
        {
            box.TextChanged -= OnTextChanged;
            box.GotKeyboardFocus -= OnGotFocus;
            box.Unloaded -= OnUnloaded;
        }
    }

    private static void OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) LastFocused = box;
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, LastFocused)) LastFocused = null;
    }

    private static void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox box) return;
        if (_suppress) return;

        var settings = SettingsProvider?.Invoke();
        if (settings is null || !settings.AutoReplaceEnabled) return;

        var pairs = settings.EffectiveAutoReplace();
        if (pairs.Count == 0) return;

        var result = AutoReplace.Apply(box.Text, box.CaretIndex, pairs);
        if (result is not { } r) return;

        // Our write re-enters TextChanged; suppress that pass so we don't loop.
        _suppress = true;
        try
        {
            box.Text = r.Text;
            box.CaretIndex = r.Caret;
        }
        finally
        {
            _suppress = false;
        }
    }

    /// <summary>
    /// Inserts <paramref name="symbol"/> into the last-focused assisted TextBox
    /// at its caret (replacing any selection), then restores focus and places the
    /// caret after the symbol. No-op if nothing has been focused yet.
    /// </summary>
    public static void InsertIntoLastFocused(string symbol)
    {
        if (string.IsNullOrEmpty(symbol)) return;
        if (LastFocused is not { } box) return;

        var start = box.SelectionLength > 0 ? box.SelectionStart : box.CaretIndex;
        var removeLen = box.SelectionLength;

        _suppress = true;
        try
        {
            box.Text = box.Text.Remove(start, removeLen).Insert(start, symbol);
            box.CaretIndex = start + symbol.Length;
        }
        finally
        {
            _suppress = false;
        }

        box.Focus();
    }
}
