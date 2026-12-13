using System.IO;

namespace ClaudeFuel;

/// <summary>Log simples em %LOCALAPPDATA%\ClaudeFuel\claudefuel.log.</summary>
internal static class Log
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeFuel", "claudefuel.log");

    static readonly object Gate = new();
    static string? _last;

    public static void Info(string message) => Write("INFO", message);

    public static void Error(Exception ex, string? context = null) =>
        Write("ERRO", context is null ? ex.ToString() : $"{context}: {ex}");

    static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                // Evita encher o arquivo quando o mesmo erro se repete a cada tick.
                if (message == _last) return;
                _last = message;
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Log nunca deve derrubar o app.
        }
    }
}
