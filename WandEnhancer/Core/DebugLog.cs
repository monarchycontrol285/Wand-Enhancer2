using System;
using System.IO;

namespace WandEnhancer.Core
{
    /// <summary>
    /// Verbose diagnostics written to debug.txt next to the launcher. Only active when an
    /// empty enable-debug.txt marker file exists in that folder. Records patch decisions and
    /// launch events only; no account data, tokens or personal details are written.
    /// </summary>
    internal static class DebugLog
    {
        public const string MarkerFileName = "enable-debug.txt";
        public const string FileName = "debug.txt";

        private static string _path;

        public static bool Enabled => _path != null;

        public static void Open(string directory)
        {
            try
            {
                if (string.IsNullOrEmpty(directory) || !File.Exists(Path.Combine(directory, MarkerFileName)))
                {
                    _path = null;
                    return;
                }

                _path = Path.Combine(directory, FileName);
                Write("=== debug logging enabled");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                _path = null;
            }
        }

        public static void Write(string message)
        {
            if (_path == null)
            {
                return;
            }

            try
            {
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Diagnostics must never stop a launch.
            }
        }
    }
}
