using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using ShotDesk.Core.Editor;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public partial class AnchorCropWindow : Window
{
    private readonly TextBox _widthBox;
    private readonly TextBox _heightBox;
    private readonly TextBlock _errorText;
    private readonly List<Button> _anchorButtons = new();
    private CropAnchor _selectedAnchor = CropAnchor.TopLeft;

    public AnchorCropWindow() : this(800, 600)
    {
    }

    public AnchorCropWindow(int currentWidth, int currentHeight)
    {
        InitializeComponent();

        bool ko = LocalizedStrings.Current.IsKorean;
        Title = LocalizedStrings.Current.ActionExactCrop;
        this.FindControl<TextBlock>("HeaderLabel")!.Text = ko ? "기준점 정밀 자르기 (px)" : "Exact Anchor Crop (px)";
        this.FindControl<TextBlock>("AnchorLabel")!.Text = ko ? "유지할 기준 위치" : "Keep Anchor Position";
        this.FindControl<Button>("ApplyBtn")!.Content = LocalizedStrings.Current.ToolCrop;
        this.FindControl<Button>("CancelBtn")!.Content = LocalizedStrings.Current.TextPromptCancel;

        _widthBox = this.FindControl<TextBox>("WidthBox")!;
        _heightBox = this.FindControl<TextBox>("HeightBox")!;
        _errorText = this.FindControl<TextBlock>("ErrorText")!;
        _widthBox.Text = currentWidth.ToString();
        _heightBox.Text = currentHeight.ToString();

        string[] names = { "AncTL", "AncTC", "AncTR", "AncML", "AncCC", "AncMR", "AncBL", "AncBC", "AncBR" };
        foreach (var n in names)
        {
            var b = this.FindControl<Button>(n);
            if (b is not null) _anchorButtons.Add(b);
        }
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnAnchorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<CropAnchor>(tag, out var anchor)) return;

        _selectedAnchor = anchor;
        foreach (var b in _anchorButtons)
            b.Classes.Set("active", ReferenceEquals(b, btn));
    }

    private void OnApplyClick(object? sender, RoutedEventArgs e)
    {
        if (int.TryParse(_widthBox.Text?.Trim(), out int w) && int.TryParse(_heightBox.Text?.Trim(), out int h) && w >= 4 && h >= 4)
        {
            _errorText.IsVisible = false;
            Close((w, h, _selectedAnchor));
        }
        else
        {
            _errorText.Text = LocalizedStrings.Current.StatusInvalidCropSize;
            _errorText.IsVisible = true;
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
