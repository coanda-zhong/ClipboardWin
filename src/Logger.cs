using System;
using System.IO;
using System.Text;

namespace ClipboardWin
{
    internal static class Logger
    {
        private const long MaxLogBytes = 2 * 1024 * 1024;
        private static readonly object sync = new object();
        private static volatile bool debugEnabled;

        public static bool DebugEnabled
        {
            get { return debugEnabled; }
            set { debugEnabled = value; }
        }

        public static string DataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ClipboardWin");
            }
        }

        public static string ErrorLogPath
        {
            get { return Path.Combine(DataDir, "error.log"); }
        }

        public static string DebugLogPath
        {
            get { return Path.Combine(DataDir, "debug.log"); }
        }

        public static void Error(string context, Exception ex)
        {
            if (ex == null && string.IsNullOrEmpty(context)) return;
            string line = FormatLine("ERROR", context, ex != null ? ex.ToString() : "");
            WriteLine(ErrorLogPath, line);
            if (debugEnabled)
            {
                WriteLine(DebugLogPath, line);
            }
        }

        public static void Error(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            string line = FormatLine("ERROR", "App", message);
            WriteLine(ErrorLogPath, line);
            if (debugEnabled)
            {
                WriteLine(DebugLogPath, line);
            }
        }

        public static void Debug(string category, string message)
        {
            if (!debugEnabled) return;
            WriteLine(DebugLogPath, FormatLine("DEBUG", category, message));
        }

        public static void Debug(string category, string message, Exception ex)
        {
            if (!debugEnabled) return;
            string detail = message ?? "";
            if (ex != null)
            {
                if (detail.Length > 0) detail += " | ";
                detail += ex.GetType().Name + ": " + ex.Message;
            }
            WriteLine(DebugLogPath, FormatLine("DEBUG", category, detail));
        }

        private static string FormatLine(string level, string category, string message)
        {
            string cat = string.IsNullOrEmpty(category) ? "App" : category;
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                + " [" + level + "] [" + cat + "] "
                + (message ?? "")
                + Environment.NewLine;
        }

        private static void WriteLine(string path, string text)
        {
            lock (sync)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    if (File.Exists(path))
                    {
                        FileInfo info = new FileInfo(path);
                        if (info.Length > MaxLogBytes)
                        {
                            string backup = path + ".old";
                            try
                            {
                                if (File.Exists(backup)) File.Delete(backup);
                                File.Move(path, backup);
                            }
                            catch
                            {
                                try { File.WriteAllText(path, "", Encoding.UTF8); }
                                catch { }
                            }
                        }
                    }

                    File.AppendAllText(path, text, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }
    }
}
