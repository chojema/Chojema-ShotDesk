using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public partial class TextPromptWindow : Window
{
    private TextBox? _inputBox;

    public TextPromptWindow()
    {
        InitializeComponent();
        var L = LocalizedStrings.Current;
        Title = L.TextPromptTitle;
        this.FindControl<TextBlock>("PromptLabel")!.Text = L.TextPromptTitle;
        this.FindControl<Button>("OkButton")!.Content = L.TextPromptOk;
        this.FindControl<Button>("CancelButton")!.Content = L.TextPromptCancel;
        _inputBox = this.FindControl<TextBox>("InputBox");
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _inputBox?.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Enter)
            Close(_inputBox?.Text);
        else if (e.Key == Key.Escape)
            Close(null);
    }

    private void OnOkClick(object? sender, RoutedEventArgs e) => Close(_inputBox?.Text);
    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
