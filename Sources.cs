using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PoiLiveText
{
    public sealed class Tags
    {
        public static readonly (string group, (string name, string insert, string about)[] tags)[] Groups =
        {
            ("Time", new[]
            {
                ("Time", "{time}", "The time right now."),
                ("Date", "{date}", "Today's date, like Dec 2."),
                ("Countdown", "{countdown}", "The time left until the moment set in Settings."),
                ("Timer", "{timer}", "The timer below, counting up from when you start it."),
                ("Session", "{session}", "How long this app has been open.")
            }),
            ("Music", new[]
            {
                ("Song", "{song}", "The song your media player is playing."),
                ("Artist", "{artist}", "Who the song is by."),
                ("Player", "{player}", "The app that is playing it.")
            }),
            ("Computer", new[]
            {
                ("CPU", "{cpu}%", "How busy the processor is, from 0 to 100."),
                ("GPU", "{gpu}%", "How busy the graphics card is, from 0 to 100."),
                ("GPU temp", "{gputemp}°", "The graphics card's temperature in Celsius."),
                ("VRAM", "{vram}%", "How full the graphics card's memory is, from 0 to 100."),
                ("VRAM GB", "{vramgb} GB", "How much of the graphics card's memory is in use."),
                ("Memory", "{ram}%", "How full the computer's memory is, from 0 to 100."),
                ("Memory GB", "{ramgb} GB", "How much of the computer's memory is in use."),
                ("Window", "{window}", "The title of the window you have in front.")
            }),
            ("VRChat", new[]
            {
                ("World", "{world}", "The world you are in."),
                ("Players", "{players}", "How many players are in your instance, you included."),
                ("Heart rate", "{bpm}", "Your heart rate, from the source picked in Settings."),
                ("OSC parameter", "{osc:Name}", "The last value VRChat or another app sent for an avatar parameter. Replace Name with the parameter's name.")
            }),
            ("Weather", new[]
            {
                ("Weather", "{weather}", "The sky over the city set in Settings, like Cloudy."),
                ("Temperature", "{temp}°", "The temperature in that city.")
            })
        };

        static readonly Regex Pattern = new Regex(@"\{(time|date|countdown|timer|session|song|artist|player|cpu|gpu|gputemp|vram|vramgb|ram|ramgb|window|world|players|bpm|weather|temp|osc:[^{}]+)\}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly string[] Times = { "H:mm", "h:mm tt", "h:mmtt", "h tt", "htt", "H:mm:ss" };

        public readonly Stopwatch Timer = new Stopwatch();
        public bool Clock24;
        public volatile string Song = "", Artist = "", Player = "";
        public Stats Stats;
        public VrcLog Log;
        public Weather Weather;
        public ConcurrentDictionary<string, object> Parameters;
        public DateTime? Target { get; private set; }

        readonly Stopwatch open = Stopwatch.StartNew();
        string counting;
        int beats;
        long beatAt;

        public void Beat(int value)
        {
            beats = value;
            Interlocked.Exchange(ref beatAt, Stopwatch.GetTimestamp());
        }

        public int Beats => beats > 0 && Stopwatch.GetElapsedTime(Interlocked.Read(ref beatAt)).TotalSeconds < 30 ? beats : 0;

        public static bool Uses(string text, string tag) => text != null && text.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0;

        public void CountTo(string text)
        {
            text = (text ?? "").Trim();
            if (text == counting) return;
            counting = text;
            Target = Moment(text, DateTime.Now);
        }

        // A bare time is the next time the clock shows it. A date without a year is the next one to come.
        public static DateTime? Moment(string text, DateTime now)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (DateTime.TryParseExact(text, Times, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                var today = now.Date + time.TimeOfDay;
                return today > now ? today : today.AddDays(1);
            }
            if (!DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var when) && !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) return null;
            return when <= now && !Regex.IsMatch(text, @"\d{4}") ? when.AddYears(1) : when;
        }

        public static string Clock(TimeSpan span) => span.TotalHours >= 1
            ? (int)span.TotalHours + span.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture)
            : span.Minutes + span.ToString(@"\:ss", CultureInfo.InvariantCulture);

        static string Rough(TimeSpan span) => span.TotalHours >= 1 ? (int)span.TotalHours + "h " + span.Minutes + "m" : span.Minutes + "m";

        public string Left()
        {
            if (Target == null) return "--";
            var left = Target.Value - DateTime.Now;
            if (left <= TimeSpan.Zero) return "0:00";
            return left.TotalDays >= 1 ? left.Days + "d " + left.Hours + "h" : left.TotalHours >= 1 ? Rough(left) : Clock(left);
        }

        static string Number(int value) => value >= 0 ? value.ToString(CultureInfo.InvariantCulture) : "--";

        static string Number(float value) => value >= 0 ? value.ToString("0.0", CultureInfo.InvariantCulture) : "--";

        string Sent(string name)
        {
            object value = null;
            Parameters?.TryGetValue(name.Trim(), out value);
            return value is bool flag ? (flag ? "On" : "Off") : value is float real ? real.ToString("0.##", CultureInfo.InvariantCulture) : value is int whole ? whole.ToString(CultureInfo.InvariantCulture) : value as string ?? "--";
        }

        public string Resolve(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text ?? "";
            var now = DateTime.Now;
            return Pattern.Replace(text, match =>
            {
                string tag = match.Groups[1].Value;
                if (tag.StartsWith("osc:", StringComparison.OrdinalIgnoreCase)) return Sent(tag.Substring(4));
                switch (tag.ToLowerInvariant())
                {
                    case "time": return now.ToString(Clock24 ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);
                    case "date": return now.ToString("MMM d", CultureInfo.InvariantCulture);
                    case "countdown": return Left();
                    case "timer": return Clock(Timer.Elapsed);
                    case "session": return Rough(open.Elapsed);
                    case "song": return Song;
                    case "artist": return Artist;
                    case "player": return Player;
                    case "cpu": return Number(Stats?.Cpu ?? -1);
                    case "gpu": return Number(Stats?.Gpu ?? -1);
                    case "gputemp": return Number(Stats?.GpuHeat ?? -1);
                    case "vram": return Number(Stats?.Vram ?? -1);
                    case "vramgb": return Number(Stats?.VramUsed ?? -1f);
                    case "ram": return Number(Stats?.Ram ?? -1);
                    case "ramgb": return Number(Stats?.RamUsed ?? -1f);
                    case "window": return Stats?.Window.Length > 40 ? Stats.Window.Substring(0, 40) : Stats?.Window ?? "";
                    case "world": return Log?.World ?? "";
                    case "players": return Log?.Players > 0 ? Log.Players.ToString(CultureInfo.InvariantCulture) : "--";
                    case "weather": return Weather?.Sky ?? "";
                    case "temp": return Weather != null && Weather.Degrees != PoiLiveText.Weather.Unknown ? Weather.Degrees.ToString(CultureInfo.InvariantCulture) : "--";
                    default: return Beats > 0 ? Beats.ToString(CultureInfo.InvariantCulture) : "--";
                }
            });
        }
    }

    public static class NowPlaying
    {
        public static async Task<(string song, string artist, string player)> Read()
        {
            try
            {
#if WINDOWS
                var manager = await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                var session = manager.GetCurrentSession();
                if (session == null || session.GetPlaybackInfo().PlaybackStatus != Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) return ("", "", "");
                var media = await session.TryGetMediaPropertiesAsync();
                return (media.Title ?? "", media.Artist ?? "", Name(session.SourceAppUserModelId));
#else
                if (!OperatingSystem.IsLinux()) return ("", "", "");
                string names = await Run("busctl", "--user list --no-legend");
                foreach (string player in names.Split('\n').Select(line => line.Split(' ')[0]).Where(name => name.StartsWith("org.mpris.MediaPlayer2.", StringComparison.Ordinal)))
                {
                    string reply = await Run("busctl", "--user --json=short get-property " + player + " /org/mpris/MediaPlayer2 org.mpris.MediaPlayer2.Player PlaybackStatus Metadata");
                    var lines = reply.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length < 2) continue;
                    using (var status = JsonDocument.Parse(lines[0]))
                        if (status.RootElement.GetProperty("data").GetString() != "Playing") continue;
                    using (var metadata = JsonDocument.Parse(lines[1]))
                    {
                        var data = metadata.RootElement.GetProperty("data");
                        string song = data.TryGetProperty("xesam:title", out var title) ? title.GetProperty("data").GetString() : "";
                        string artist = data.TryGetProperty("xesam:artist", out var artists) ? string.Join(", ", artists.GetProperty("data").EnumerateArray().Select(a => a.GetString())) : "";
                        return (song ?? "", artist ?? "", Name(player.Substring(23).Split('.')[0]));
                    }
                }
                return ("", "", "");
#endif
            }
            catch { return ("", "", ""); }
        }

        // Windows names a player by its app id, like Spotify.exe, and Linux by its bus name.
        static string Name(string id)
        {
            string name = id ?? "";
            name = name.Substring(name.LastIndexOf('!') + 1);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            switch (name.ToLowerInvariant())
            {
                case "msedge": return "Edge";
                case "308046b0af4a39cb": return "Firefox";
                case "microsoft.zunemusic": return "Media Player";
                case "vlc": return "VLC";
            }
            name = name.Substring(name.LastIndexOf('.') + 1);
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : "";
        }

        public static async Task<string> Run(string program, string arguments)
        {
            using (var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true }))
            {
                string output = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();
                return output;
            }
        }
    }

    public sealed class Pulsoid : IDisposable
    {
        public event Action<int> Beat;
        public volatile string Problem;

        CancellationTokenSource running;

        public void Start(string token)
        {
            Stop();
            token = (token ?? "").Trim();
            if (token.Length == 0) { Problem = "Paste your Pulsoid token to read your heart rate."; return; }
            Problem = null;
            running = new CancellationTokenSource();
            var stop = running.Token;
            Task.Run(() => Listen(token, stop));
        }

        public void Stop()
        {
            running?.Cancel();
            running = null;
            Problem = null;
        }

        async Task Listen(string token, CancellationToken stop)
        {
            int wait = 2;
            var buffer = new byte[4096];
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using (var socket = new ClientWebSocket())
                    {
                        socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
                        await socket.ConnectAsync(new Uri("wss://dev.pulsoid.net/api/v1/data/real_time?response_mode=text_plain_only_heart_rate"), stop);
                        Problem = null;
                        wait = 2;
                        while (socket.State == WebSocketState.Open)
                        {
                            var message = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), stop);
                            if (message.MessageType == WebSocketMessageType.Close) break;
                            string text = Encoding.UTF8.GetString(buffer, 0, message.Count).Trim();
                            if (!int.TryParse(text, out int beats) && text.StartsWith("{"))
                                using (var json = JsonDocument.Parse(text))
                                    beats = json.RootElement.GetProperty("data").GetProperty("heart_rate").GetInt32();
                            if (beats > 0) Beat?.Invoke(beats);
                        }
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (WebSocketException e)
                {
                    Problem = e.Message.Contains("401") || e.Message.Contains("403") ? "Pulsoid didn't accept this token." : "Can't reach Pulsoid. Trying again.";
                }
                catch { Problem = "Can't reach Pulsoid. Trying again."; }
                try { await Task.Delay(wait * 1000, stop); }
                catch { return; }
                wait = Math.Min(wait * 2, 30);
            }
        }

        public void Dispose() => Stop();
    }
}
