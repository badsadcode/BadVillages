using System.Globalization;
using Avalonia;

namespace BadVillages.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // One number format everywhere: the UI is in English and recipes use decimal points.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
