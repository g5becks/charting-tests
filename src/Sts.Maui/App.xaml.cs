namespace Sts.Maui;

public partial class App : Application
{
    readonly MainPage page;
    public App(MainPage page) { InitializeComponent(); this.page = page; }
    protected override Window CreateWindow(IActivationState? activationState) => new(page) { Title = "STS (MAUI Blazor Hybrid)", Width = 1540, Height = 800, X = 20, Y = 20 };
}
