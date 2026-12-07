using System.Windows.Controls;
using QuizBuilder.App.ViewModels;

namespace QuizBuilder.App.Views;

public partial class AnalyticsView : UserControl
{
    private readonly AnalyticsViewModel _viewModel;

    public AnalyticsView(AnalyticsViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

        InitializeComponent();
        DataContext = viewModel;

        // Recompute when the tab becomes visible, so numbers reflect any attempt
        // just taken on the Take tab.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) _viewModel.EnsureFresh();
        };
    }
}
