using QuizBuilder.Player.ViewModels;

namespace QuizBuilder.Player.Views;

public partial class IdentityPage : ContentPage
{
    private readonly IdentityViewModel _vm;

    // Auto-skip only on the FIRST appearance (app launch). Without this guard,
    // navigating back here on purpose (e.g. a future "switch user") would bounce
    // straight forward again.
    private bool _autoSkipChecked;

    public IdentityPage(IdentityViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    // If the taker is already known (identity persisted from a prior launch),
    // skip this screen and go straight to the library -- so switching apps or
    // relaunching doesn't force re-entering name and email every time.
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_autoSkipChecked) return;
        _autoSkipChecked = true;
        if (_vm.ShouldSkipToLibrary)
            await Shell.Current.GoToAsync("library");
    }

    // Validate-on-blur: mark the field touched when focus leaves it, which is
    // when the inline error (if any) becomes visible. Keystroke-time validation
    // would nag while the user is still typing.
    private void OnFirstNameUnfocused(object? sender, FocusEventArgs e) => _vm.MarkFirstNameTouched();
    private void OnLastNameUnfocused(object? sender, FocusEventArgs e) => _vm.MarkLastNameTouched();
    private void OnEmailUnfocused(object? sender, FocusEventArgs e) => _vm.MarkEmailTouched();
}
