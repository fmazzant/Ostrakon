namespace MauiSample;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	// No flush here: UseMauiDefaults() flushes when the window is stopped or destroyed.
	protected override Window CreateWindow(IActivationState? activationState) => new(new AppShell());
}
