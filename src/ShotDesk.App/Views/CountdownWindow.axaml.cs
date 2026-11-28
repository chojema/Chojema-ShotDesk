using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public partial class CountdownWindow : Window
{
    private readonly TextBlock _countText;
    private readonly CancellationTokenSource _cts = new();

    public CountdownWindow()
    {
        InitializeComponent();
        _countText = this.FindControl<TextBlock>("CountText")!;
        this.FindControl<TextBlock>("HintText")!.Text = LocalizedStrings.Current.IsKorean ? "초 후 캡처 (ESC 취소)" : "s (ESC cancel)";

        var primary = Screens.Primary;
        if (primary is not null)
        {
            Position = new PixelPoint(
                primary.WorkingArea.X + primary.WorkingArea.Width - 220,
                primary.WorkingArea.Y + primary.WorkingArea.Height - 80);
        }
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public async Task<bool> RunCountdownAsync(int seconds)
    {
        if (seconds <= 0) return true;
        Show();
        try
        {
            for (int remaining = seconds; remaining > 0; remaining--)
            {
                _countText.Text = remaining.ToString();
                await Task.Delay(1000, _cts.Token);
            }
            Close();
            return true;
        }
        catch (OperationCanceledException)
        {
            Close();
            return false;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
            _cts.Cancel();
    }

    protected override void OnClosed(EventArgs e)
    {
        _cts.Dispose();
        base.OnClosed(e);
    }
}
