using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PoiLiveText
{
    public sealed class Layout
    {
        public string Parameter = "PoiText";
        public int[] Lines = { 16 };
        public int Slots;
        public bool Found;

        public int Count => Lines.Sum();

        // Seconds for a full change to reach other players when the avatar syncs a few letters at a time.
        public double SyncSeconds => Slots <= 0 || Slots >= Count ? 0 : Math.Ceiling(Count / (double)Slots) * .13;

        public bool Same(Layout other) => other != null && Parameter == other.Parameter && Slots == other.Slots && Lines.SequenceEqual(other.Lines);

        public static int[] ParseLines(string text)
        {
            var lines = (text ?? "").Split(new[] { ',', ' ', ';', 'x' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(part => int.TryParse(part, out int letters) ? Math.Clamp(letters, 0, 128) : 0).Where(letters => letters > 0).Take(4).ToList();
            int room = 128;
            for (int i = 0; i < lines.Count; i++) { lines[i] = Math.Min(lines[i], room); room -= lines[i]; }
            lines.RemoveAll(letters => letters <= 0);
            return lines.Count > 0 ? lines.ToArray() : new[] { 16 };
        }
    }

    // Without a font file, characters sit in the cell of their own code, like the fonts that ship with Poiyomi.
    public sealed class FontMap
    {
        readonly Dictionary<int, int> cells = new Dictionary<int, int>();

        public bool Loaded => cells.Count > 0;

        public int Cell(int character)
        {
            if (character == ' ') return 32;
            if (cells.Count > 0) return cells.TryGetValue(character, out int cell) ? cell : cells.TryGetValue('?', out int unknown) ? unknown : 32;
            return character > 32 && character < 127 || character > 160 && character < 256 ? character : '?';
        }

        // A font made in Unity's Text Font window lists its characters in a PNG text chunk: "version range origin cell:hex:advance ...".
        public static FontMap Read(string path)
        {
            var map = new FontMap();
            try
            {
                var data = File.ReadAllBytes(path);
                for (int at = 8; at + 12 <= data.Length;)
                {
                    int length = data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3];
                    string type = Encoding.ASCII.GetString(data, at + 4, 4);
                    if (length < 0 || at + 12 + length > data.Length || type == "IDAT") break;
                    if (type == "tEXt")
                    {
                        string text = Encoding.Latin1.GetString(data, at + 8, length);
                        int split = text.IndexOf('\0');
                        if (split > 0 && text.Substring(0, split) == "PoiyomiFont")
                            foreach (string entry in text.Substring(split + 1).Split(' '))
                            {
                                var parts = entry.Split(':');
                                if (parts.Length == 3 && int.TryParse(parts[0], out int cell) && int.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out int character))
                                    map.cells[character] = cell;
                            }
                    }
                    at += 12 + length;
                }
            }
            catch { }
            return map;
        }
    }

    public enum LongText { Pages, Scroll, Cut }

    public sealed class Board
    {
        public Layout Layout = new Layout();
        public FontMap Font = new FontMap();
        public LongText Mode;
        public double PageSeconds = 4;
        public bool Center;

        string shown;
        Layout laidOut;
        List<string> rows = new List<string>();
        int step;
        double nextStep, followUntil;

        public int[] Glyphs { get; private set; } = new int[0];
        public int Pages { get; private set; } = 1;
        public int Page { get; private set; }

        // While typing, stay on the last page so the newest words are showing.
        public void Follow(double now) => followUntil = now + 2;

        int Capacity(int row) => Layout.Lines[row % Layout.Lines.Length];

        static string Clean(string text)
        {
            var clean = new StringBuilder();
            foreach (char letter in (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' '))
                if (letter == '\n' || !char.IsControl(letter)) clean.Append(letter);
            return clean.ToString().Trim('\n', ' ');
        }

        void Wrap(string text)
        {
            rows = new List<string>();
            foreach (string paragraph in text.Split('\n'))
            {
                var row = new StringBuilder();
                foreach (string word in paragraph.Split(' '))
                {
                    string left = word;
                    if (row.Length > 0 && row.Length + 1 + left.Length <= Capacity(rows.Count)) { row.Append(' ').Append(left); continue; }
                    if (row.Length > 0) { rows.Add(row.ToString()); row.Clear(); }
                    while (left.Length > Capacity(rows.Count))
                    {
                        int room = Capacity(rows.Count);
                        rows.Add(left.Substring(0, room));
                        left = left.Substring(room);
                    }
                    row.Append(left);
                }
                rows.Add(row.ToString());
            }
        }

        public int[] Frame(string text, double now)
        {
            text = Clean(text);
            int lines = Layout.Lines.Length;
            if (text != shown || !Layout.Same(laidOut))
            {
                bool restart = shown == null || !Layout.Same(laidOut) || Mode != LongText.Pages;
                shown = text;
                laidOut = new Layout { Parameter = Layout.Parameter, Lines = Layout.Lines.ToArray(), Slots = Layout.Slots };
                Wrap(text);
                // A clock or other changing text stays on its page instead of starting over.
                if (restart) { step = 0; nextStep = now + Hold; }
            }
            bool ticker = Mode == LongText.Scroll && lines == 1 && text.Replace('\n', ' ').Length > Layout.Lines[0];
            int steps = Mode == LongText.Cut ? 1
                : ticker ? text.Length + 3
                : Mode == LongText.Scroll ? (rows.Count > lines ? rows.Count + 1 : 1)
                : Math.Max(1, (rows.Count + lines - 1) / lines);
            if (steps > 1 && now >= nextStep)
            {
                step++;
                nextStep = now + (ticker ? Math.Max(.25, Layout.SyncSeconds) : Mode == LongText.Scroll ? Math.Max(1.5, Layout.SyncSeconds + 1) : Hold);
            }
            if (step >= steps) step = 0;
            if (now < followUntil && Mode == LongText.Pages)
            {
                step = steps - 1;
                nextStep = now + Hold;
            }
            Pages = steps;
            Page = step;

            var frame = new int[Layout.Count];
            Glyphs = new int[frame.Length];
            for (int i = 0; i < frame.Length; i++) frame[i] = Glyphs[i] = 32;
            if (ticker)
            {
                string stream = text.Replace('\n', ' ') + "   ";
                Put(frame, 0, Layout.Lines[0], stream.Substring(step) + stream);
                return frame;
            }
            int first = Mode == LongText.Scroll ? step : step * lines, offset = 0;
            for (int line = 0; line < lines; line++)
            {
                int row = first + line;
                if (Mode == LongText.Scroll && rows.Count > lines) row %= rows.Count + 1;
                if (row < rows.Count)
                {
                    int room = Layout.Lines[line], pad = Center ? Math.Max(0, (room - rows[row].EnumerateRunes().Count()) / 2) : 0;
                    Put(frame, offset + pad, room - pad, rows[row]);
                }
                offset += Layout.Lines[line];
            }
            return frame;
        }

        public double Hold => Math.Max(PageSeconds, Layout.SyncSeconds + 1.5);

        void Put(int[] frame, int offset, int room, string text)
        {
            int slot = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                if (slot >= room) break;
                int cell = Font.Cell(rune.Value);
                Glyphs[offset + slot] = cell == Font.Cell('?') ? '?' : rune.Value;
                frame[offset + slot++] = cell;
            }
        }
    }
}
