namespace Fin.Maui;

public partial class App : Application
{
    readonly MainPage page;
    public App(MainPage page)
    {
        InitializeComponent(); this.page = page;
        // Diagnostics: WebKit on Mac Catalyst suspends WebContent when the scene is not foreground-active.
        Dispatcher.StartTimer(TimeSpan.FromSeconds(2), () =>
        {
            var app = UIKit.UIApplication.SharedApplication;
            var scenes = string.Join(",", app.ConnectedScenes.ToArray().Select(s => ((UIKit.UIScene)s).ActivationState.ToString()));
            Fin.Core.Trace.Write($"APPSTATE {app.ApplicationState} scenes={scenes}");
            return true;
        });
    }
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(page) { Title = "AgentX Charts - MAUI Blazor Hybrid", Width = 1400, Height = 950, X = 40, Y = 40 };
}
