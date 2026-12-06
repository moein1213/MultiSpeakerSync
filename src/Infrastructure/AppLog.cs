using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MultiSpeakerSync.Infrastructure
{
    public static class AppLog
    {
        private static readonly object LogLock = new object();
        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MultiSpeakerSync");
        private static readonly string LogDir = Path.Combine(AppDataDir, "logs");
        private static readonly string MainLogPath = Path.Combine(LogDir, "sync.log");
        private static readonly string BackupLogPath = Path.Combine(LogDir, "sync.log.1");
        private const long MaxBytes = 262144; // 256 KB

        public static string LogDirectory { get { return LogDir; } }
        public static string LogPath { get { return MainLogPath; } }

        public static void Write(string message)
        {
            Write("INFO", message);
        }

        public static void WriteError(string message)
        {
            Write("ERROR", message);
        }

        public static void Write(string level, string message)
        {
            try
            {
                lock (LogLock)
                {
                    if (!Directory.Exists(LogDir))
                        Directory.CreateDirectory(LogDir);

                    if (File.Exists(MainLogPath))
                    {
                        var fi = new FileInfo(MainLogPath);
                        if (fi.Length >= MaxBytes)
                        {
                            try
                            {
                                if (File.Exists(BackupLogPath)) File.Delete(BackupLogPath);
                                File.Move(MainLogPath, BackupLogPath);
                            }
                            catch { }
                        }
                    }

                    string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                    string line = string.Format(CultureInfo.InvariantCulture, "{0} [{1}] {2}{3}",
                        ts, level ?? "INFO", message ?? "", Environment.NewLine);
                    File.AppendAllText(MainLogPath, line, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static string ReadTail(int maxLines)
        {
            try
            {
                lock (LogLock)
                {
                    if (!File.Exists(MainLogPath)) return "";
                    string[] all = File.ReadAllLines(MainLogPath, Encoding.UTF8);
                    int start = Math.Max(0, all.Length - Math.Max(1, maxLines));
                    var sb = new StringBuilder();
                    for (int i = start; i < all.Length; i++)
                        sb.AppendLine(all[i]);
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }
    }
}
