using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using SkiaSharp;
using ShotDesk.Core.Editor;
using ShotDesk.Core.Localization;

namespace ShotDesk.App.Views;

public partial class CutoutWindow : Window
{
    private readonly ComboBox _dirCombo;
    private readonly TextBox _startBox;
    private readonly TextBox _endBox;
    private readonly ComboBox _styleCombo;

    public CutoutWindow() : this(800, 600, null)
    {
    }

    public CutoutWindow(int imgW, int imgH, SKRect? selection)
    {
        InitializeComponent();
        bool ko = LocalizedStrings.Current.IsKorean;
        Title = LocalizedStrings.Current.ActionCutout;
        this.FindControl<TextBlock>("HeaderLabel")!.Text = ko ? "중간 영역 제거 후 연결 (Cutout)" : "Cutout & Join Strip";
        this.FindControl<TextBlock>("DirLabel")!.Text = ko ? "제거 방향" : "Direction";
        this.FindControl<TextBlock>("StyleLabel")!.Text = ko ? "절단 이음새 표시" : "Seam Style";

        _dirCombo = this.FindControl<ComboBox>("DirCombo")!;
        if (_dirCombo.Items[0] is ComboBoxItem d0) d0.Content = ko ? "가로 띠 제거 (상·하 연결)" : "Horizontal Strip (Join Top & Bottom)";
        if (_dirCombo.Items[1] is ComboBoxItem d1) d1.Content = ko ? "세로 띠 제거 (좌·우 연결)" : "Vertical Strip (Join Left & Right)";

        _styleCombo = this.FindControl<ComboBox>("StyleCombo")!;
        if (_styleCombo.Items[0] is ComboBoxItem s0) s0.Content = ko ? "물결 곡선" : "Wave Curve";
        if (_styleCombo.Items[1] is ComboBoxItem s1) s1.Content = ko ? "종이 찢김" : "Torn Paper";
        if (_styleCombo.Items[2] is ComboBoxItem s2) s2.Content = ko ? "직선" : "Straight Line";
        _styleCombo.SelectedIndex = 0;

        _startBox = this.FindControl<TextBox>("StartBox")!;
        _endBox = this.FindControl<TextBox>("EndBox")!;

        if (selection is { } sel && sel.Width >= 4 && sel.Height >= 4)
        {
            bool vertical = sel.Height > sel.Width * 1.3;
            _dirCombo.SelectedIndex = vertical ? 1 : 0;
            _startBox.Text = ((int)(vertical ? sel.Left : sel.Top)).ToString();
            _endBox.Text = ((int)(vertical ? sel.Right : sel.Bottom)).ToString();
        }
        else
        {
            _dirCombo.SelectedIndex = 0;
            _startBox.Text = (imgH / 3).ToString();
            _endBox.Text = (imgH * 2 / 3).ToString();
        }

        this.FindControl<Button>("OkBtn")!.Content = LocalizedStrings.Current.TextPromptOk;
        this.FindControl<Button>("CancelBtn")!.Content = LocalizedStrings.Current.TextPromptCancel;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (!int.TryParse(_startBox.Text, out int s) || !int.TryParse(_endBox.Text, out int end))
        {
            Close(null);
            return;
        }

        var dir = _dirCombo.SelectedIndex == 1 ? CutoutDirection.Vertical : CutoutDirection.Horizontal;
        var style = _styleCombo.SelectedIndex switch
        {
            1 => CutoutSeamStyle.Torn,
            2 => CutoutSeamStyle.Straight,
            _ => CutoutSeamStyle.Wave
        };
        Close((dir, s, end, style));
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
