using System.Windows;

namespace Estr.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(ServerSettings.FromEnvironment());
    }
}
