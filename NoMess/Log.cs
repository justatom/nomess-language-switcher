namespace NoMess;

/// <summary>Debug log, enabled by running with --debug. Writes NoMess.log next to the config.</summary>
internal static class Log
{
    public static bool On { get; set; }
    static readonly string FilePath = Path.Combine(Path.GetDirectoryName(AppConfig.FilePath)!, App.FileBase + ".log");
    static readonly object Gate = new();

    public static void Write(string line)
    {
        if (!On) return;
        lock (Gate)
        {
            try { File.AppendAllText(FilePath, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}"); } catch { }
        }
    }
}
