using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace PoiLiveText
{
    public sealed class Engine : IDisposable
    {
        public readonly Settings Settings;
        public readonly VrcLink Link = new VrcLink();
        public readonly Board Board = new Board();
        public readonly Tags Tags = new Tags();
        public readonly Pulsoid Pulsoid = new Pulsoid();
        public readonly Stats Stats = new Stats();
        public readonly VrcLog Log = new VrcLog();
        public readonly Weather Weather = new Weather();

        // As long as VRChat keeps a chatbox message up.
        const double RelayedSeconds = 30;

        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly object gate = new object();
        string own, relayed, mirrored, font = "", token, place;
        double relayedUntil, ownUntil, typingUntil, nextMirror, nextFull, nextRotate, nextSong, nextStats, nextWeather;
        int rotation, listening, used;
        bool rotating, reading, measuring, forecasting, placed;
        volatile bool resend;

        public Layout Layout { get; private set; }
        public int[] Frame { get; private set; } = new int[0];
        public string Shown { get; private set; } = "";
        public bool FromApp { get; private set; }
        public string LastRelayed { get; private set; }

        double Now => clock.Elapsed.TotalSeconds;

        public Engine(Settings settings)
        {
            Settings = settings;
            own = settings.Message ?? "";
            Tags.Stats = Stats;
            Tags.Log = Log;
            Tags.Weather = Weather;
            Tags.Parameters = Link.Values;
            Link.Chatbox += text =>
            {
                lock (gate)
                {
                    relayed = string.IsNullOrEmpty(text) ? null : text;
                    relayedUntil = Now + RelayedSeconds;
                    if (relayed != null) LastRelayed = relayed;
                }
            };
            Link.HeartRate += beats => { if (Settings.HeartSource == 2) Tags.Beat(beats); };
            Link.Changed += () => resend = true;
            Pulsoid.Beat += Tags.Beat;
            Apply();
        }

        public void Apply()
        {
            Link.RelayToChatbox = Settings.RelayToChatbox;
            Link.HeartParameter = Settings.HeartParameter ?? "";
            Link.Preferred = Settings.Parameter ?? "";
            if (!Link.Connected) Link.SetTarget(Settings.Address, Settings.Port);
            if (Settings.FindVRChat) Link.StartFinding();
            else Link.StopFinding();

            int port = Settings.Relay ? Settings.RelayPort : 0;
            if (port != listening)
            {
                listening = port;
                if (port > 0) Link.StartRelay(port);
                else Link.StopRelay();
            }

            string wanted = Settings.HeartSource == 1 ? Settings.PulsoidToken ?? "" : null;
            if (wanted != token)
            {
                token = wanted;
                if (wanted != null) Pulsoid.Start(wanted);
                else Pulsoid.Stop();
            }

            if ((Settings.FontFile ?? "") != font)
            {
                font = Settings.FontFile ?? "";
                Board.Font = File.Exists(font) ? FontMap.Read(font) : new FontMap();
            }
            Board.Mode = Settings.LongText == 2 ? LongText.Cut : LongText.Pages;
            Board.PageSeconds = Math.Clamp(Settings.PageSeconds, 1, 120);
            Board.Center = Settings.Center;
            Tags.Clock24 = Settings.Clock24;
            Tags.CountTo(Settings.CountdownTo);
            resend = true;
        }

        public void Show(string text, bool typing)
        {
            double now = Now;
            own = text ?? "";
            lock (gate) relayed = null;
            ownUntil = now + Math.Max(Settings.RotateSeconds, 2);
            if (typing)
            {
                Board.Follow(now);
                typingUntil = now + 1;
            }
            else
            {
                typingUntil = 0;
                mirrored = null;
            }
        }

        Layout Manual() => new Layout { Parameter = string.IsNullOrWhiteSpace(Settings.Parameter) ? "PoiText" : Settings.Parameter.Trim(), Lines = Layout.ParseLines(Settings.LineLetters) };

        public void Tick()
        {
            double now = Now;
            Layout = Settings.ManualLayout || !Settings.FindVRChat ? Manual() : Link.Found ?? (Link.Connected ? null : Manual());

            string raw;
            lock (gate) raw = relayed != null && now < relayedUntil ? relayed : null;
            FromApp = raw != null;
            bool advanced = false;
            if (raw == null && Settings.Rotate && Settings.Saved.Count > 0 && now >= ownUntil)
            {
                if (now >= nextRotate)
                {
                    if (rotating) rotation++;
                    advanced = true;
                }
                rotating = true;
                raw = Settings.Saved[rotation % Settings.Saved.Count];
            }
            else if (raw == null)
            {
                rotating = false;
                raw = own;
            }

            Feed(FromApp ? "" : raw, now);

            string text = FromApp ? raw : Tags.Resolve(raw);
            Shown = text;
            if (Layout == null)
            {
                Frame = new int[0];
                return;
            }
            Board.Layout = Layout;
            Frame = Board.Frame(text, now);
            if (advanced) nextRotate = now + Math.Max(Math.Max(Settings.RotateSeconds, 2), Board.Pages * Board.Hold);

            bool all = resend || now >= nextFull;
            if (all)
            {
                nextFull = now + 5;
                resend = false;
            }
            // Used and Shown go before the letters when the text grows and after them when it shrinks,
            // so other players never get a text cut short or an empty bubble.
            int inUse = Array.FindLastIndex(Frame, code => code > 32) + 1;
            bool shown = !string.IsNullOrWhiteSpace(text), longer = inUse > used;
            if (longer) Link.SendUsed(Layout, inUse, all);
            if (shown) Link.SendShown(Layout, true, all);
            Link.SendFrame(Layout, Frame, all);
            if (!longer) Link.SendUsed(Layout, inUse, all);
            if (!shown) Link.SendShown(Layout, false, all);
            used = inUse;

            if (!Settings.MirrorToChatbox || FromApp) mirrored = null;
            else if (text != mirrored && now >= nextMirror && now >= typingUntil)
            {
                if (mirrored != null || text.Length > 0)
                {
                    Link.SendChatbox(text.Length > 144 ? text.Substring(0, 144) : text);
                    nextMirror = now + 1.5;
                }
                mirrored = text;
            }
        }

        void Feed(string raw, double now)
        {
            if ((Tags.Uses(raw, "{song}") || Tags.Uses(raw, "{artist}") || Tags.Uses(raw, "{player}")) && now >= nextSong && !reading)
            {
                nextSong = now + 3;
                reading = true;
                NowPlaying.Read().ContinueWith(read =>
                {
                    if (read.Status == TaskStatus.RanToCompletion) (Tags.Song, Tags.Artist, Tags.Player) = read.Result;
                    reading = false;
                });
            }

            bool processor = Tags.Uses(raw, "{cpu}"), memory = Tags.Uses(raw, "{ram"), graphics = Tags.Uses(raw, "{gpu") || Tags.Uses(raw, "{vram"), window = Tags.Uses(raw, "{window}");
            if ((processor || memory || graphics || window) && now >= nextStats && !measuring)
            {
                nextStats = now + 1;
                measuring = true;
                Task.Run(() =>
                {
                    Stats.Read(processor, memory, graphics, window);
                    measuring = false;
                });
            }

            if (Tags.Uses(raw, "{world}") || Tags.Uses(raw, "{players}")) Log.Start();

            // Wait for typing to stop before looking a city up, then refresh every 15 minutes.
            string city = (Settings.City ?? "").Trim() + (Settings.Fahrenheit ? " F" : " C");
            if (city != place)
            {
                place = city;
                placed = false;
                nextWeather = now + 1.5;
            }
            if (now >= nextWeather && !forecasting && (!placed || Tags.Uses(raw, "{weather}") || Tags.Uses(raw, "{temp}")))
            {
                nextWeather = now + 900;
                placed = true;
                forecasting = true;
                Weather.Read(Settings.City, Settings.Fahrenheit).ContinueWith(_ => forecasting = false);
            }
        }

        public static string Describe(Layout layout)
        {
            int first = layout.Lines[0], lines = layout.Lines.Length;
            string letters = layout.Lines.All(line => line == first)
                ? (lines == 1 ? "1 line of " + first + " letters" : lines + " lines of " + first + " letters")
                : string.Join(" + ", layout.Lines) + " letters";
            return layout.Parameter + ", " + letters;
        }

        // 0 working, 1 waiting, 2 needs attention.
        public (int kind, string title, string detail) Status()
        {
            if (Layout == null) return (2, "This avatar has no Live Text", "Set it up in Unity from the material's Text section, or set the letters by hand in Settings.");
            if (!Settings.FindVRChat) return (0, "Sending to " + Link.Target, Describe(Layout));
            if (Link.Connected) return (0, "Connected to VRChat", Describe(Layout));
            return (1, "Looking for VRChat", "Turn on OSC in VRChat's radial menu under Options. Until then: " + Describe(Layout));
        }

        public void Dispose()
        {
            Pulsoid.Dispose();
            Log.Dispose();
            Link.Dispose();
        }
    }
}
