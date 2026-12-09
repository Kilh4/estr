using System.Windows;

namespace Estr.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var model = new MainViewModel(ServerSettings.FromEnvironment());
        DataContext = model;
        Closed += (_, _) => model.Dispose(); // the window owns the view model for its lifetime
    }

    private MainViewModel Model => (MainViewModel)DataContext;

    // A PasswordBox does not bind (by design, the password stays out of view-model state); the click hands it over once.
    private async void OnSignIn(object sender, RoutedEventArgs e)
    {
        await Model.SignInAsync(Password.Password, CancellationToken.None);
        Password.Clear();
    }
}
