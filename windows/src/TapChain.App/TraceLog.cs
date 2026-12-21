using System;
using System.IO;

namespace TapChain.App
{
    internal static class TraceLog
    {
        private static readonly string Path = ReadPath();

        private static string ReadPath()
        {
            try { return Environment.GetEnvironmentVariable("TAPCHAIN_TRACE_FILE"); }
            catch { return null; }
        }

        public static void Write(string message)
        {
            if (string.IsNullOrEmpty(Path)) return;
            try { File.AppendAllText(Path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n"); }
            catch { }
        }
    }
}
