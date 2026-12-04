namespace Fin.Maui;

public partial class MainPage : ContentPage
{
    public MainPage(NativeChartHost host, StartPath start)
    {
        InitializeComponent();
        if (!string.IsNullOrEmpty(start.Path)) blazorWebView.StartPath = start.Path;
        host.AttachOverlay(overlay);
    }
}
