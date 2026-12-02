using Microsoft.UI.Xaml;

namespace ExpenseTracker.App;

public partial class App : Application
{
    private Window? window;
    private Mutex? instanceMutex;
    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        instanceMutex = new Mutex(true, "Local\\ExpenseTracker.PersonalLedger", out var firstInstance);
        if (!firstInstance) { Exit(); return; }
        window = new MainWindow();
        window.Activate();
    }
}
