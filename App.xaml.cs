using Microsoft.UI.Xaml;
using WinUiStarter.Services;

namespace WinUiStarter;

/// <summary>
/// Application entry point and lifecycle coordinator.
/// </summary>
public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
        OutputService = new ScriptureOutputService();
        SongOutputService = new SongOutputService();
        HttpService = new ScriptureHttpService(OutputService, SongOutputService);
    }

    public ScriptureOutputService OutputService { get; }

    public SongOutputService SongOutputService { get; }

    public ScriptureHttpService HttpService { get; }

    public Window? MainWindowInstance => _window;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        HttpService.Start();

        _window = new MainWindow();
        _window.Closed += (_, _) => HttpService.Dispose();
        _window.Activate();
    }
}
