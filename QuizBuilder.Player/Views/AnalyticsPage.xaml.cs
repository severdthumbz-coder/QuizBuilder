using QuizBuilder.Player.ViewModels;

namespace QuizBuilder.Player.Views;

public partial class AnalyticsPage : ContentPage
{
    private readonly AnalyticsViewModel _vm;

    public AnalyticsPage(AnalyticsViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    // Subscribe to the singleton history service only while on screen (see
    // HistoryPage for the full rationale). Appearing also recomputes, so numbers
    // reflect an attempt just finished.
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.Attach();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Detach();
    }
}
