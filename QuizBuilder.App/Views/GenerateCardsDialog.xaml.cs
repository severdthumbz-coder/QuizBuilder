using System.Windows;
using QuizBuilder.App.ViewModels;
using QuizBuilder.Core.Interfaces;

namespace QuizBuilder.App.Views;

/// <summary>
/// Asks how to group study cards generated from the quiz: keep the quiz's
/// sections, put them all in one named section, or use no sections. On OK the
/// chosen <see cref="StudyCardGenerationRequest"/> is available in
/// <see cref="Result"/>.
/// </summary>
public partial class GenerateCardsDialog : Window
{
    public GenerateCardsDialog()
    {
        InitializeComponent();
    }

    /// <summary>The user's choice, or null if they cancelled.</summary>
    public StudyCardGenerationRequest? Result { get; private set; }

    private void OnGenerateClick(object sender, RoutedEventArgs e)
    {
        var mode = OwnOption.IsChecked == true
            ? StudyCardGenerationMode.OwnSection
            : NoneOption.IsChecked == true
                ? StudyCardGenerationMode.NoSections
                : StudyCardGenerationMode.KeepQuizSections;

        Result = new StudyCardGenerationRequest
        {
            Mode = mode,
            OwnSectionName = mode == StudyCardGenerationMode.OwnSection ? OwnName.Text : null,
        };

        DialogResult = true;
    }
}
