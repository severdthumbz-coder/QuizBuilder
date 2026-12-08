using QuizBuilder.Player.ViewModels;

namespace QuizBuilder.Player.Views;

public partial class StreaksPage : ContentPage
{
    private readonly StreaksViewModel _viewModel;

    public StreaksPage(StreaksViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.Refresh();   // reflect any study activity since last shown
    }
}
