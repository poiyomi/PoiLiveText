using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PoiLiveText
{
    public sealed class Settings
    {
        public string Message { get; set; } = "";
        public bool SendAsTyped { get; set; } = true;
        public bool MirrorToChatbox { get; set; }
        public List<string> Saved { get; set; } = new List<string>();
        public bool Rotate { get; set; }
        public double RotateSeconds { get; set; } = 15;

        public bool Relay { get; set; } = true;
        public int RelayPort { get; set; } = 9020;
        public bool RelayToChatbox { get; set; } = true;

        public int LongText { get; set; }
        public double PageSeconds { get; set; } = 4;
        public bool Center { get; set; } = true;
        public bool Clock24 { get; set; }
        public int HeartSource { get; set; }
        public string PulsoidToken { get; set; } = "";
        public string HeartParameter { get; set; } = "HR";
        public string CountdownTo { get; set; } = "";
        public string City { get; set; } = "";
        public bool Fahrenheit { get; set; }
        public string FontFile { get; set; } = "";

        public bool FindVRChat { get; set; } = true;
        public string Address { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 9000;
        public bool ManualLayout { get; set; }
        public string Parameter { get; set; } = "PoiText";
        public string LineLetters { get; set; } = "16";

        static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PoiLiveText");
        static string File => Path.Combine(Folder, "settings.json");

        public static Settings Load()
        {
            try
            {
                if (System.IO.File.Exists(File)) return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new Settings();
            }
            catch { }
            return new Settings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }
}
