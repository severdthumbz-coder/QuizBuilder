using System;
using System.Globalization;
using System.Windows.Data;
using QuizBuilder.Core.Services;

namespace QuizBuilder.App.Converters;

/// <summary>
/// Renders a <see cref="BankDifficulty"/> as a friendly label for combo boxes.
/// Unspecified reads as "Any difficulty" so it works both as the row's "not set"
/// value and as the filter's "any" option — the same enum serves both, and in
/// both places Unspecified means "no constraint / not chosen".
/// </summary>
public sealed class BankDifficultyLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is BankDifficulty d
            ? d switch
            {
                BankDifficulty.Easy => "Easy",
                BankDifficulty.Medium => "Medium",
                BankDifficulty.Hard => "Hard",
                _ => "Any difficulty",
            }
            : "Any difficulty";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
