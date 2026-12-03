using Avalonia.Controls;
using Toolbox.App.ViewModels;

namespace Toolbox.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainWindowViewModel vm && !vm.Settings.UseMica)
                TransparencyLevelHint = [WindowTransparencyLevel.None];
        };
    }
}
