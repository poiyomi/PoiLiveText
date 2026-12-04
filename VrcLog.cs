using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PoiLiveText
{
    public sealed class VrcLog : IDisposable
    {
        public volatile string World = "";
        public volatile int Players;

        CancellationTokenSource running;

        public void Start()
        {
            if (running != null) return;
            running = new CancellationTokenSource();
            var stop = running.Token;
            Task.Run(() => Follow(stop));
        }

        static IEnumerable<string> Folders()
        {
            if (OperatingSystem.IsWindows())
            {
                yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "VRChat", "VRChat");
                yield break;
            }
            // On Linux VRChat runs under Proton, so the log is inside its Steam library.
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var libraries = new List<string>();
            foreach (string steam in new[] { ".local/share/Steam", ".steam/steam", ".var/app/com.valvesoftware.Steam/.local/share/Steam" }.Select(folder => Path.Combine(home, folder)))
            {
                libraries.Add(steam);
                string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(list)) libraries.AddRange(Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"").Select(match => match.Groups[1].Value));
            }
            foreach (string library in libraries.Distinct())
                yield return Path.Combine(library, "steamapps", "compatdata", "438100", "pfx", "drive_c", "users", "steamuser", "AppData", "LocalLow", "VRChat", "VRChat");
        }

        static string Newest()
        {
            try { return Folders().Where(Directory.Exists).SelectMany(folder => Directory.GetFiles(folder, "output_log_*.txt")).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(); }
            catch { return null; }
        }

        async Task Follow(CancellationToken stop)
        {
            string path = null;
            long at = 0;
            var here = new HashSet<string>();
            var line = new MemoryStream();
            var buffer = new byte[1 << 16];
            while (!stop.IsCancellationRequested)
            {
                string newest = Newest();
                if (newest != path)
                {
                    path = newest;
                    at = 0;
                    here.Clear();
                    line.SetLength(0);
                    World = "";
                }
                if (path != null)
                    try
                    {
                        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            file.Seek(at, SeekOrigin.Begin);
                            int read;
                            while ((read = await file.ReadAsync(buffer, 0, buffer.Length, stop)) > 0)
                            {
                                at += read;
                                for (int start = 0; start < read;)
                                {
                                    int end = Array.IndexOf(buffer, (byte)'\n', start, read - start);
                                    line.Write(buffer, start, (end < 0 ? read : end) - start);
                                    if (end < 0) break;
                                    Line(line.GetBuffer().AsSpan(0, (int)line.Length), here);
                                    line.SetLength(0);
                                    start = end + 1;
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException) { return; }
                    catch { }
                Players = here.Count;
                try { await Task.Delay(2000, stop); }
                catch { return; }
            }
        }

        void Line(ReadOnlySpan<byte> line, HashSet<string> here)
        {
            int tag = line.IndexOf("[Behaviour] "u8);
            if (tag < 0) return;
            string text = Encoding.UTF8.GetString(line.Slice(tag + 12)).Trim();
            if (text.StartsWith("Entering Room: ", StringComparison.Ordinal))
            {
                World = text.Substring(15).Trim();
                here.Clear();
            }
            else if (text.StartsWith("OnPlayerJoined ", StringComparison.Ordinal)) here.Add(text.Substring(15));
            else if (text.StartsWith("OnPlayerLeft ", StringComparison.Ordinal)) here.Remove(text.Substring(13));
            else if (text == "OnLeftRoom")
            {
                World = "";
                here.Clear();
            }
        }

        public void Dispose()
        {
            running?.Cancel();
            running = null;
        }
    }
}
