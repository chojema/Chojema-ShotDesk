using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using ShotDesk.Core.Localization;
using ShotDesk.Core.Platform;

namespace ShotDesk.App.Views;

public partial class OcrResultWindow : Window
{
    private readonly IClipboardService? _clipboard;
    private readonly TextBox _resultBox;

    public OcrResultWindow() : this(string.Empty, null)
    {
    }

    public OcrResultWindow(string recognizedText, IClipboardService? clipboard)
    {
        _clipboard = clipboard;
        InitializeComponent();

        var L = LocalizedStrings.Current;
        Title = L.OcrTitle;
        this.FindControl<TextBlock>("HeaderLabel")!.Text = L.OcrTitle;
        this.FindControl<Button>("CopyBtn")!.Content = L.ActionCopy;
        this.FindControl<Button>("CloseBtn")!.Content = L.TextPromptOk;

        _resultBox = this.FindControl<TextBox>("ResultBox")!;
        _resultBox.Text = string.IsNullOrWhiteSpace(recognizedText) ? L.OcrEmpty : recognizedText;
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (_clipboard is not null && !string.IsNullOrWhiteSpace(_resultBox.Text))
            await _clipboard.CopyTextAsync(_resultBox.Text);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
