using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public enum SavePromptChoice
{
    Cancel,
    DontSave,
    Save
}

public partial class ConfirmSaveWindow : Window
{
    public ConfirmSaveWindow()
    {
        InitializeComponent();
        var L = LocalizedStrings.Current;
        Title = L.ConfirmSaveTitle;
        this.FindControl<TextBlock>("MessageLabel")!.Text = L.ConfirmSaveMessage;
        this.FindControl<Button>("YesBtn")!.Content = L.ConfirmSaveYes;
        this.FindControl<Button>("NoBtn")!.Content = L.ConfirmSaveNo;
        this.FindControl<Button>("CancelBtn")!.Content = L.TextPromptCancel;
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnYesClick(object? sender, RoutedEventArgs e) => Close(SavePromptChoice.Save);
    private void OnNoClick(object? sender, RoutedEventArgs e) => Close(SavePromptChoice.DontSave);
    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(SavePromptChoice.Cancel);
}
