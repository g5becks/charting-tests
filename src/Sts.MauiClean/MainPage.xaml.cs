namespace Sts.Maui;

public partial class MainPage : ContentPage
{
    public MainPage(IStartPath start)
    {
        InitializeComponent();
        if (!string.IsNullOrEmpty(start.Path)) blazorWebView.StartPath = start.Path;
    }
}
