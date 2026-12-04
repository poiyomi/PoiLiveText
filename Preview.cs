using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PoiLiveText
{
    sealed class Preview : Control
    {
        public Engine Engine;

        const int Wide = 32;
        const double Gap = 6;
        static readonly Typeface Face = new Typeface("Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

        static double CellWidth(double width, Layout layout)
        {
            int longest = 1;
            foreach (int letters in layout.Lines) longest = Math.Max(longest, Math.Min(letters, Wide));
            return Math.Floor(Math.Clamp(width / longest, 6, 26));
        }

        static double Tall(double width, Layout layout)
        {
            if (layout == null) return 44;
            double cell = CellWidth(width, layout), height = -Gap;
            foreach (int letters in layout.Lines) height += (letters + Wide - 1) / Wide * Math.Round(cell * 1.4) + Gap;
            return height;
        }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? 460 : available.Width;
            return new Size(width, Tall(width, Engine?.Layout));
        }

        public override void Render(DrawingContext context)
        {
            var layout = Engine?.Layout;
            if (layout == null) return;
            var glyphs = Engine.Board.Glyphs;
            double cell = CellWidth(Bounds.Width, layout), tall = Math.Round(cell * 1.4), y = 0;
            int slot = 0;
            foreach (int letters in layout.Lines)
            {
                double left = Math.Floor((Bounds.Width - Math.Min(letters, Wide) * cell) / 2);
                for (int i = 0; i < letters; i++, slot++)
                {
                    var box = new Rect(left + i % Wide * cell + 1, y + i / Wide * tall + 1, cell - 2, tall - 2);
                    context.DrawRectangle(Look.Cell, null, box, 3, 3);
                    int glyph = slot < glyphs.Length ? glyphs[slot] : 32;
                    if (glyph == 32) continue;
                    var text = new FormattedText(char.ConvertFromUtf32(glyph), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, cell * .82, Look.Text);
                    context.DrawText(text, new Point(box.X + (box.Width - text.Width) / 2, box.Y + (box.Height - text.Height) / 2));
                }
                y += (letters + Wide - 1) / Wide * tall + Gap;
            }
        }
    }
}
