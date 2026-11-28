using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using SkiaSharp;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public partial class BorderPromptWindow : Window
{
    private readonly TextBox _thicknessBox;
    private SKColor _selectedColor;

    public BorderPromptWindow() : this(new SKColor(100, 116, 139))
    {
    }

    public BorderPromptWindow(SKColor initialColor)
    {
        _selectedColor = initialColor;
        InitializeComponent();

        bool ko = LocalizedStrings.Current.IsKorean;
        Title = LocalizedStrings.Current.ActionBorder;
        this.FindControl<TextBlock>("HeaderLabel")!.Text = ko ? "외곽 테두리 추가" : "Add Outer Border";
        this.FindControl<TextBlock>("ThicknessLabel")!.Text = ko ? "테두리 두께 (px)" : "Border Thickness (px)";
        this.FindControl<Button>("OkBtn")!.Content = LocalizedStrings.Current.TextPromptOk;
        this.FindControl<Button>("CancelBtn")!.Content = LocalizedStrings.Current.TextPromptCancel;
        _thicknessBox = this.FindControl<TextBox>("ThicknessBox")!;

        foreach (var b in this.GetLogicalDescendants().OfType<Button>())
        {
            if (b.Tag is not string { Length: > 0 } tag || tag[0] != '#') continue;
            string name = LocalizedStrings.Current.ColorName(tag);
            ToolTip.SetTip(b, name);
            AutomationProperties.SetName(b, name);
        }
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void OnColorPick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex && SKColor.TryParse(hex, out var c))
            _selectedColor = c;
    }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (int.TryParse(_thicknessBox.Text, out int t) && t > 0)
            Close((t, _selectedColor));
        else
            Close(null);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
