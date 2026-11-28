using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using ShotDesk.Core.Editor;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public partial class TornEdgeWindow : Window
{
    private readonly CheckBox _chkTop;
    private readonly CheckBox _chkBottom;
    private readonly CheckBox _chkLeft;
    private readonly CheckBox _chkRight;
    private readonly TextBox _depthBox;

    public TornEdgeWindow()
    {
        InitializeComponent();
        bool ko = LocalizedStrings.Current.IsKorean;
        Title = LocalizedStrings.Current.ActionTornEdge;
        this.FindControl<TextBlock>("HeaderLabel")!.Text = ko ? "종이 찢김 효과 적용 변 선택" : "Select Torn Edges";
        this.FindControl<TextBlock>("DepthLabel")!.Text = ko ? "찢김 깊이 (px)" : "Tear Depth (px)";

        _chkTop = this.FindControl<CheckBox>("ChkTop")!;
        _chkBottom = this.FindControl<CheckBox>("ChkBottom")!;
        _chkLeft = this.FindControl<CheckBox>("ChkLeft")!;
        _chkRight = this.FindControl<CheckBox>("ChkRight")!;

        _chkTop.Content = ko ? "상단" : "Top";
        _chkBottom.Content = ko ? "하단" : "Bottom";
        _chkLeft.Content = ko ? "좌측" : "Left";
        _chkRight.Content = ko ? "우측" : "Right";

        this.FindControl<Button>("OkBtn")!.Content = LocalizedStrings.Current.TextPromptOk;
        this.FindControl<Button>("CancelBtn")!.Content = LocalizedStrings.Current.TextPromptCancel;
        _depthBox = this.FindControl<TextBox>("DepthBox")!;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        var sides = TornEdgeSides.None;
        if (_chkTop.IsChecked == true) sides |= TornEdgeSides.Top;
        if (_chkBottom.IsChecked == true) sides |= TornEdgeSides.Bottom;
        if (_chkLeft.IsChecked == true) sides |= TornEdgeSides.Left;
        if (_chkRight.IsChecked == true) sides |= TornEdgeSides.Right;

        int depth = int.TryParse(_depthBox.Text, out int d) && d >= 4 ? d : 10;
        Close(sides != TornEdgeSides.None ? (sides, depth) : null);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
