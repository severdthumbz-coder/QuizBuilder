using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using QuizBuilder.App.ViewModels;

namespace QuizBuilder.App.Views;

public partial class QuestionBankView : UserControl
{
    private readonly QuestionBankViewModel _viewModel;

    public QuestionBankView(QuestionBankViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

        InitializeComponent();
        DataContext = viewModel;

        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) _viewModel.OnActivated();
            else _viewModel.OnDeactivated();
        };

        // A row's Add/Replace-image button asks the VM, which raises this; the
        // file dialog is a view concern, mirroring the editor's image attach.
        _viewModel.ImageAttachRequested += OnImageAttachRequested;
    }

    private void OnImageAttachRequested(object? sender, Guid entryId)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp|All files|*.*",
            Title = "Add image to bank question",
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var bytes = File.ReadAllBytes(dialog.FileName);
            _viewModel.AttachImage(entryId, bytes, Path.GetFileName(dialog.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not read that image: {ex.Message}",
                "Image", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
