using Avalonia;

namespace Faxina.Gui;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        GuiLog.Write("GUI starting");

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            GuiLog.Write("Fatal error", exception);
            throw;
        }
        finally
        {
            GuiLog.Write("GUI stopped");
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
