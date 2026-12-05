namespace MauiSample;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell());

		// iOS and Android may suspend or kill the app once it is in the background:
		// write pending entries before that happens.
		window.Stopped += async (_, _) => await LogFiles.FlushAsync(TimeSpan.FromSeconds(2));
		window.Destroying += async (_, _) => await LogFiles.FlushAsync(TimeSpan.FromSeconds(2));

		return window;
	}
}
