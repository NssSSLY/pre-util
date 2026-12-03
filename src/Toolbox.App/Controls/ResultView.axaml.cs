using Avalonia.Controls;
using Avalonia.Interactivity;
using Toolbox.App.ViewModels;

namespace Toolbox.App.Controls;

public partial class ResultView : UserControl
{
    public ResultView() => InitializeComponent();

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ResultViewModel { Text: { } text }) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null) return;
        await clipboard.SetTextAsync(text);
        CopyLabel.Text = "已复制";
        await Task.Delay(1500);
        CopyLabel.Text = "复制";
    }
}
