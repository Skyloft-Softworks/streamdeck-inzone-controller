using System;
using System.Collections.Generic;
using System.IO;

namespace InzoneDeck
{
    /// <summary>A small log next to the plugin, in the folder Stream Deck's own support tools look in.</summary>
    public static class Log
    {
        const int KeptLines = 200;
        const long MaxBytes = 512 * 1024;
        static readonly object Gate = new object();
        static readonly Queue<string> Recent = new Queue<string>();
        static string file;

        public static void Open(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, "inzone-deck.log");
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    File.Copy(path, path + ".old", true);
                    File.Delete(path);
                }
                file = path;
            }
            catch (Exception) { file = null; }
        }

        public static void Info(string message)
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}";
            lock (Gate)
            {
                Recent.Enqueue(line);
                if (Recent.Count > KeptLines) Recent.Dequeue();
                if (file == null) return;
                try { File.AppendAllText(file, line + Environment.NewLine); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public static void Error(string where, Exception ex) => Info($"{where}: {ex.GetType().Name}: {ex.Message}");

        public static string[] Tail()
        {
            lock (Gate) return Recent.ToArray();
        }
    }
}
