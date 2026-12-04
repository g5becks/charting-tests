using Fin.Maui;
namespace Sts.Maui;

public partial class MainPage : ContentPage
{
    public MainPage(NativeChartHost host, IStartPath start)
    {
        InitializeComponent();
        if (!string.IsNullOrEmpty(start.Path)) blazorWebView.StartPath = start.Path;
        host.AttachOverlay(overlay);
        MauiHostInfo.WebView = blazorWebView; MauiHostInfo.Overlay = overlay;
    }
}
