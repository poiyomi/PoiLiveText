using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace PoiLiveText
{
    sealed class MainWindow : Window
    {
        readonly Settings settings;
        readonly Engine engine;
        readonly bool keep;
        readonly Preview preview = new Preview();
        readonly Ellipse dot = new Ellipse { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock status = Look.Title(""), detail = Look.Label("", true, 12), page = Look.Label("", true, 12);
        readonly TextBlock relayStatus = Look.Label(""), relayLast = Look.Label("", true, 12), heartStatus = Look.Label("", true, 12);
        readonly TextBlock countdownStatus = Look.Label("", true, 12), weatherStatus = Look.Label("", true, 12), timerValue = Look.Label("0:00", false, 18);
        readonly Ellipse relayDot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel saved = new StackPanel { Spacing = 6 };
        readonly Button[] tabs = new Button[3];
        readonly Control[] pages = new Control[3];
        readonly ContentControl body = new ContentControl();
        TextBox message, fontPath;
        Button timerStart;
        int[] drawn;
        Layout measured;
        bool dirty;
        int ticks;

        public MainWindow(string[] args)
        {
            int shot = Array.IndexOf(args, "--shot");
            keep = shot < 0;
            settings = keep ? Settings.Load() : Demo();
            engine = new Engine(settings);
            preview.Engine = engine;

            Title = "Poi Live Text";
            Width = 520;
            Height = 780;
            MinWidth = 440;
            MinHeight = 520;
            Background = Look.Back;
            try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://PoiLiveText/icon.png"))); }
            catch { }

            pages[0] = TextPage();
            pages[1] = AppsPage();
            pages[2] = SettingsPage();
            Content = Shell();
            Select(!keep && args.Length > shot + 2 && int.TryParse(args[shot + 2], out int tab) ? Math.Clamp(tab, 0, 2) : 0);

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (_, _) => Tick();
            timer.Start();
            Tick();
            Closing += (_, _) =>
            {
                timer.Stop();
                if (keep) settings.Save();
                engine.Dispose();
            };
            if (!keep && args.Length > shot + 1)
                DispatcherTimer.RunOnce(() =>
                {
                    var image = new RenderTargetBitmap(new PixelSize((int)Bounds.Width * 2, (int)Bounds.Height * 2), new Vector(192, 192));
                    image.Render(this);
                    image.Save(args[shot + 1], new PngBitmapEncoderOptions());
                    Close();
                }, TimeSpan.FromSeconds(1.5));
        }

        static Settings Demo() => new Settings
        {
            Message = "Hello! It's {time}", ManualLayout = true, LineLetters = "16, 16", FindVRChat = false, Port = 9028, RelayPort = 9029,
            Saved = { "Be right back", "Listening to {song} by {artist}", "{bpm} bpm" }
        };

        Control Shell()
        {
            var header = Look.Column(4, Look.Row(dot, status), detail);
            header.Margin = new Thickness(18, 16, 18, 12);

            var board = new Border { Background = Look.Input, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 14), Margin = new Thickness(16, 0), Child = preview };
            page.HorizontalAlignment = HorizontalAlignment.Right;
            page.Margin = new Thickness(18, 4, 18, 0);

            var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 6, 16, 0) };
            string[] names = { "Text", "Chatbox apps", "Settings" };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var tab = new Button { Content = names[i], FontSize = 13, Padding = new Thickness(14, 8), CornerRadius = new CornerRadius(0), BorderThickness = new Thickness(0, 0, 0, 2) };
                tab.Resources["ButtonBackground"] = Look.Clear;
                tab.Resources["ButtonBackgroundPointerOver"] = Look.Brush("#424242");
                tab.Resources["ButtonBackgroundPressed"] = Look.Brush("#3e3e3e");
                tab.Click += (_, _) => Select(index);
                tabs[i] = tab;
                strip.Children.Add(tab);
            }
            var rule = new Border { Height = 1, Background = Look.Line, Margin = new Thickness(16, 0) };

            var top = Look.Column(0, header, board, page, strip, rule);
            var scroll = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            var dock = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);
            dock.Children.Add(scroll);
            return dock;
        }

        void Select(int index)
        {
            for (int i = 0; i < 3; i++)
            {
                var edge = i == index ? Look.Accent : Look.Clear;
                foreach (string state in new[] { "", "PointerOver", "Pressed" })
                {
                    tabs[i].Resources["ButtonBorderBrush" + state] = edge;
                    tabs[i].Resources["ButtonForeground" + state] = i == index ? Look.Text : Look.Dim;
                }
                tabs[i].FontWeight = i == index ? FontWeight.SemiBold : FontWeight.Normal;
            }
            body.Content = pages[index];
        }

        static StackPanel Page(params Control[] sections)
        {
            var page = Look.Column(12, sections);
            page.Margin = new Thickness(16, 14, 16, 18);
            return page;
        }

        void Changed()
        {
            dirty = true;
            engine.Apply();
        }

        Control TextPage()
        {
            message = new TextBox { Text = settings.Message, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76, MaxHeight = 160, FontSize = 14, PlaceholderText = "Type a message" };
            message.TextChanged += (_, _) =>
            {
                settings.Message = message.Text ?? "";
                dirty = true;
                if (settings.SendAsTyped) engine.Show(settings.Message, true);
            };
            message.AddHandler(KeyDownEvent, (_, key) =>
            {
                if (key.Key != Key.Enter || key.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
                key.Handled = true;
                engine.Show(settings.Message, false);
            }, RoutingStrategies.Tunnel);

            var insert = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            foreach (var (group, tags) in Tags.Groups)
            {
                var name = Look.Label(group, true, 12);
                name.VerticalAlignment = VerticalAlignment.Top;
                name.Margin = new Thickness(0, 4, 12, 0);
                var chips = new WrapPanel();
                foreach (var (label, tag, about) in tags)
                {
                    var chip = Look.Press(label, () => Insert(tag));
                    chip.FontSize = 12;
                    chip.Padding = new Thickness(9, 3);
                    chip.Margin = new Thickness(0, 0, 6, 6);
                    ToolTip.SetTip(chip, about);
                    chips.Children.Add(chip);
                }
                Grid.SetRow(name, insert.RowDefinitions.Count);
                Grid.SetRow(chips, insert.RowDefinitions.Count);
                Grid.SetColumn(chips, 1);
                insert.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                insert.Children.Add(name);
                insert.Children.Add(chips);
            }

            var buttons = Look.Row(
                Look.Press("Show", () => engine.Show(settings.Message, false), true),
                Look.Press("Clear", () =>
                {
                    message.Text = "";
                    engine.Show("", false);
                }),
                Look.Press("Save", () =>
                {
                    string text = (settings.Message ?? "").Trim();
                    if (text.Length == 0 || settings.Saved.Contains(text)) return;
                    settings.Saved.Add(text);
                    dirty = true;
                    Saved();
                }));

            var write = Look.Section(null, message, buttons,
                Look.Check("Show it while I type", settings.SendAsTyped, value => { settings.SendAsTyped = value; Changed(); }),
                Look.Check("Also send it to the VRChat chatbox", settings.MirrorToChatbox, value => { settings.MirrorToChatbox = value; Changed(); }));

            var timer = engine.Tags.Timer;
            timerStart = Look.Press("Start", () => { if (timer.IsRunning) timer.Stop(); else timer.Start(); });
            timerValue.MinWidth = 76;
            var values = Look.Section("Insert a live value", insert, Look.Row(Look.Label("Timer", true, 12), timerValue, timerStart, Look.Press("Reset", timer.Reset)));

            Saved();
            var seconds = Look.Number(settings.RotateSeconds, 2, 600, value => { settings.RotateSeconds = value; Changed(); });
            var rotate = Look.Row(Look.Check("Take turns, switching every", settings.Rotate, value => { settings.Rotate = value; Changed(); }), seconds, Look.Label("seconds"));
            return Page(write, values, Look.Section("Saved messages", saved, rotate));
        }

        void Insert(string tag)
        {
            string text = message.Text ?? "";
            int at = Math.Clamp(message.CaretIndex, 0, text.Length), name = tag.IndexOf("Name", StringComparison.Ordinal);
            message.Text = text.Insert(at, tag);
            message.Focus();
            message.CaretIndex = at + tag.Length;
            if (name < 0) return;
            message.SelectionStart = at + name;
            message.SelectionEnd = at + name + 4;
        }

        void Saved()
        {
            saved.Children.Clear();
            if (settings.Saved.Count == 0) saved.Children.Add(Look.Label("Saved messages show up here.", true));
            foreach (string each in settings.Saved.ToList())
            {
                string text = each;
                var label = new TextBlock { Text = text.Replace("\r", "").Replace('\n', ' '), Foreground = Look.Text, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                var show = Look.Press("Show", () =>
                {
                    message.Text = text;
                    engine.Show(text, false);
                });
                var remove = Look.Press("Remove", () =>
                {
                    settings.Saved.Remove(text);
                    dirty = true;
                    Saved();
                });
                show.Padding = remove.Padding = new Thickness(10, 4);
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
                Grid.SetColumn(show, 1);
                Grid.SetColumn(remove, 2);
                remove.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(label);
                row.Children.Add(show);
                row.Children.Add(remove);
                saved.Children.Add(new Border { Background = Look.Input, CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 6, 6, 6), Child = row });
            }
        }

        Control AppsPage()
        {
            var about = Look.Label("Chatbox apps send their text to VRChat on port 9000. Set an app to port " + settings.RelayPort + " instead and its text shows on your avatar too. Everything else the app sends still reaches VRChat.");
            var port = Look.Number(settings.RelayPort, 1024, 65535, value =>
            {
                settings.RelayPort = (int)value;
                about.Text = "Chatbox apps send their text to VRChat on port 9000. Set an app to port " + settings.RelayPort + " instead and its text shows on your avatar too. Everything else the app sends still reaches VRChat.";
                Changed();
            });
            var listen = Look.Section("Text from other apps", about,
                Look.Check("Listen for chatbox apps", settings.Relay, value => { settings.Relay = value; Changed(); }),
                Look.Field("Port", port),
                Look.Check("Keep showing their text in the VRChat chatbox", settings.RelayToChatbox, value => { settings.RelayToChatbox = value; Changed(); }),
                Look.Row(relayDot, relayStatus), relayLast);

            var steps = Look.Section("Setting up an app",
                Look.Label("Open the app's OSC settings and change the port it sends to from 9000 to the port above. Leave the address at 127.0.0.1."),
                Look.Label("Keep this window open while you play. Text from an app stays on your avatar for 30 seconds after the app last sent it, the same as the chatbox.", true));
            return Page(listen, steps);
        }

        Control SettingsPage()
        {
            var longText = Look.Section("Long messages",
                Look.Field("When it doesn't fit", Look.Choice(settings.LongText == 2 ? 1 : 0, value => { settings.LongText = value == 1 ? 2 : 0; Changed(); }, "Show it in pages", "Cut it off")),
                Look.Field("Seconds per page", Look.Number(settings.PageSeconds, 1, 60, value => { settings.PageSeconds = value; Changed(); })));

            var lines = Look.Section("Lines", Look.Check("Center each line", settings.Center, value => { settings.Center = value; Changed(); }));

            var clock = Look.Section("Clock", Look.Check("24-hour time", settings.Clock24, value => { settings.Clock24 = value; Changed(); }));

            var countdown = Look.Section("Countdown",
                Look.Field("Count down to", Look.Box(settings.CountdownTo, value => { settings.CountdownTo = value; Changed(); }, "18:30 or 2026-12-25 18:30")),
                countdownStatus);

            var weather = Look.Section("Weather",
                Look.Field("City", Look.Box(settings.City, value => { settings.City = value; Changed(); }, "Paris or Paris, Texas")),
                Look.Check("Fahrenheit", settings.Fahrenheit, value => { settings.Fahrenheit = value; Changed(); }),
                Look.Label("The city's name is sent to open-meteo.com to look up its weather.", true, 12),
                weatherStatus);

            var token = Look.Box(settings.PulsoidToken, value => { settings.PulsoidToken = value.Trim(); Changed(); }, "Token from pulsoid.net");
            token.PasswordChar = '•';
            var heart = Look.Section("Heart rate",
                Look.Field("Read it from", Look.Choice(settings.HeartSource, value => { settings.HeartSource = value; Changed(); }, "Nothing", "Pulsoid", "An OSC parameter")),
                Look.Field("Pulsoid token", token),
                Look.Field("OSC parameter", Look.Box(settings.HeartParameter, value => { settings.HeartParameter = value.Trim(); Changed(); }, "HR")),
                heartStatus);

            fontPath = new TextBox { Text = settings.FontFile, IsReadOnly = true, FontSize = 13, PlaceholderText = "The font that comes with Poiyomi" };
            var font = Look.Section("Font",
                Look.Label("A font made in Unity's Text Font window can hold characters beyond English and Western European. Pick its texture here so those characters land on the right letters.", true),
                fontPath,
                Look.Row(Look.Press("Choose", ChooseFont), Look.Press("Use the default", () => SetFont(""))));

            var address = Look.Box(settings.Address, value => { settings.Address = value.Trim(); Changed(); }, "127.0.0.1");
            var vrchat = Look.Section("VRChat",
                Look.Check("Find VRChat by itself", settings.FindVRChat, value => { settings.FindVRChat = value; Changed(); }),
                Look.Field("Address", address),
                Look.Field("Port", Look.Number(settings.Port, 1, 65535, value => { settings.Port = (int)value; Changed(); })),
                Look.Label("The address and port are used while VRChat hasn't been found, or when finding it is turned off.", true));

            var avatar = Look.Section("Avatar letters",
                Look.Label("An avatar set up with Poiyomi's Live Text tells this app its parameter name and how many letters each line has. Set them here for an avatar that doesn't.", true),
                Look.Check("Use these instead of what the avatar says", settings.ManualLayout, value => { settings.ManualLayout = value; Changed(); }),
                Look.Field("Parameter name", Look.Box(settings.Parameter, value => { settings.Parameter = value.Trim(); Changed(); }, "PoiText")),
                Look.Field("Letters per line", Look.Box(settings.LineLetters, value => { settings.LineLetters = value; Changed(); }, "16, 16")));

            return Page(longText, lines, clock, countdown, heart, weather, font, vrchat, avatar);
        }

        async void ChooseFont()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Font texture", AllowMultiple = false, FileTypeFilter = new[] { new FilePickerFileType("Font texture") { Patterns = new[] { "*.png" } } }
            });
            string path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
            if (path != null) SetFont(path);
        }

        void SetFont(string path)
        {
            settings.FontFile = path;
            fontPath.Text = path;
            Changed();
        }

        void Tick()
        {
            engine.Tick();
            var (kind, title, about) = engine.Status();
            dot.Fill = kind == 0 ? Look.Good : kind == 1 ? Look.Wait : Look.Bad;
            if (status.Text != title) status.Text = title;
            if (detail.Text != about) detail.Text = about;

            if (measured == null != (engine.Layout == null) || measured != null && !measured.Same(engine.Layout))
            {
                measured = engine.Layout;
                preview.InvalidateMeasure();
                drawn = null;
            }
            var glyphs = engine.Board.Glyphs;
            if (drawn == null || !drawn.SequenceEqual(glyphs))
            {
                drawn = glyphs;
                preview.InvalidateVisual();
            }
            string where = (engine.FromApp ? "From another app" : "") + (engine.Board.Pages > 1 && engine.Layout != null ? (engine.FromApp ? ", page " : "Page ") + (engine.Board.Page + 1) + " of " + engine.Board.Pages : "");
            if (page.Text != where) page.Text = where;

            string problem = engine.Link.RelayProblem;
            relayDot.Fill = !settings.Relay ? Look.Dim : problem != null ? Look.Bad : Look.Good;
            string listening = !settings.Relay ? "Not listening" : problem ?? "Listening on port " + settings.RelayPort;
            if (relayStatus.Text != listening) relayStatus.Text = listening;
            string last = engine.LastRelayed == null ? "Nothing received yet." : "Last received: " + engine.LastRelayed.Replace('\n', ' ');
            if (relayLast.Text != last) relayLast.Text = last;

            int beats = engine.Tags.Beats;
            string pulse = settings.HeartSource == 0 ? "" : beats > 0 ? beats + " bpm" : settings.HeartSource == 1 ? engine.Pulsoid.Problem ?? "Waiting for Pulsoid." : "Waiting for /avatar/parameters/" + settings.HeartParameter + ".";
            if (heartStatus.Text != pulse) heartStatus.Text = pulse;
            heartStatus.IsVisible = pulse.Length > 0;

            var tags = engine.Tags;
            string elapsed = Tags.Clock(tags.Timer.Elapsed), press = tags.Timer.IsRunning ? "Pause" : "Start";
            if (timerValue.Text != elapsed) timerValue.Text = elapsed;
            if (timerStart.Content as string != press) timerStart.Content = press;

            string until = string.IsNullOrWhiteSpace(settings.CountdownTo) ? "" : tags.Target == null ? "Can't read that. Try 18:30, or a date like 2026-12-25 18:30."
                : tags.Target.Value.ToString("MMM d, " + (settings.Clock24 ? "HH:mm" : "h:mm tt"), System.Globalization.CultureInfo.InvariantCulture) + (tags.Target.Value > DateTime.Now ? " is in " + tags.Left() + "." : " has passed.");
            if (countdownStatus.Text != until) countdownStatus.Text = until;
            countdownStatus.IsVisible = until.Length > 0;

            var sky = engine.Weather;
            string forecast = string.IsNullOrWhiteSpace(settings.City) ? "" : sky.Problem ?? (sky.Degrees == Weather.Unknown ? "Looking it up." : sky.Place + ": " + sky.Degrees + "\u00b0, " + sky.Sky);
            if (weatherStatus.Text != forecast) weatherStatus.Text = forecast;
            weatherStatus.IsVisible = forecast.Length > 0;

            if (dirty && keep && ++ticks % 10 == 0)
            {
                dirty = false;
                settings.Save();
            }
        }
    }
}
