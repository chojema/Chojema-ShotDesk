using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public partial class ResizePromptWindow : Window
{
    private readonly int _origW;
    private readonly int _origH;
    private readonly TextBox _widthBox;
    private readonly TextBox _heightBox;
    private readonly CheckBox _keepAspect;
    private bool _updating;

    public ResizePromptWindow() : this(800, 600)
    {
    }

    public ResizePromptWindow(int currentWidth, int currentHeight)
    {
        _origW = Math.Max(4, currentWidth);
        _origH = Math.Max(4, currentHeight);
        InitializeComponent();

        bool ko = LocalizedStrings.Current.IsKorean;
        Title = LocalizedStrings.Current.ActionResize;
        this.FindControl<TextBlock>("HeaderText")!.Text = ko ? "이미지 크기 조절 (px)" : "Resize Image (px)";
        _keepAspect = this.FindControl<CheckBox>("KeepAspectCheck")!;
        _keepAspect.Content = ko ? "가로 세로 비율 유지" : "Maintain aspect ratio";
        this.FindControl<Button>("OkBtn")!.Content = LocalizedStrings.Current.TextPromptOk;
        this.FindControl<Button>("CancelBtn")!.Content = LocalizedStrings.Current.TextPromptCancel;

        _widthBox = this.FindControl<TextBox>("WidthBox")!;
        _heightBox = this.FindControl<TextBox>("HeightBox")!;
        _widthBox.Text = _origW.ToString();
        _heightBox.Text = _origH.ToString();

        _widthBox.TextChanged += (_, _) =>
        {
            if (_updating || _keepAspect.IsChecked != true) return;
            if (int.TryParse(_widthBox.Text, out int w) && w > 0)
            {
                _updating = true;
                _heightBox.Text = Math.Max(4, (int)Math.Round(w * (_origH / (double)_origW))).ToString();
                _updating = false;
            }
        };

        _heightBox.TextChanged += (_, _) =>
        {
            if (_updating || _keepAspect.IsChecked != true) return;
            if (int.TryParse(_heightBox.Text, out int h) && h > 0)
            {
                _updating = true;
                _widthBox.Text = Math.Max(4, (int)Math.Round(h * (_origW / (double)_origH))).ToString();
                _updating = false;
            }
        };
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (int.TryParse(_widthBox.Text, out int w) && int.TryParse(_heightBox.Text, out int h) && w >= 4 && h >= 4)
            Close((w, h));
        else
            Close(null);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
