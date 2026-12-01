using System.Text;

namespace Faxina.Gui;

internal static class GuiLog
{
    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Faxina",
        "logs",
        "gui.log");

    public static void Write(string message, Exception? exception = null)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var builder = new StringBuilder();
            builder.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] ").AppendLine(message);
            if (exception is not null)
            {
                builder.AppendLine(exception.ToString());
            }

            File.AppendAllText(LogPath, builder.ToString());
        }
        catch
        {
            // Logging must never crash the app.
        }
    }
}
