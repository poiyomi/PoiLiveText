using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace PoiLiveText
{
    static class Look
    {
        public static readonly Color AccentColor = Color.Parse("#7aadd6");
        public static readonly Color BackColor = Color.Parse("#383838");

        public static readonly IBrush Back = Brush("#383838");
        public static readonly IBrush Card = Brush("#414141");
        public static readonly IBrush Line = Brush("#4d4d4d");
        public static readonly IBrush Input = Brush("#292929");
        public static readonly IBrush Cell = Brush("#343434");
        public static readonly IBrush Text = Brush("#e4e4e4");
        public static readonly IBrush Dim = Brush("#a5a5a5");
        public static readonly IBrush Accent = Brush("#7aadd6");
        public static readonly IBrush Good = Brush("#a6e22e");
        public static readonly IBrush Wait = Brush("#e6db74");
        public static readonly IBrush Bad = Brush("#f92672");
        public static readonly IBrush Clear = Brushes.Transparent;

        public static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

        public static void Resources(IResourceDictionary resources)
        {
            foreach (string state in new[] { "", "PointerOver", "Focused", "Disabled" })
            {
                resources["TextControlBackground" + state] = Brush(state == "PointerOver" ? "#2e2e2e" : "#292929");
                resources["TextControlBorderBrush" + state] = state == "Focused" ? Accent : Brush(state == "PointerOver" ? "#666666" : "#555555");
                resources["TextControlForeground" + state] = state == "Disabled" ? Dim : Text;
            }
            foreach (string state in new[] { "", "PointerOver", "Pressed", "Disabled" })
            {
                resources["ButtonBackground" + state] = Brush(state == "PointerOver" ? "#5c5c5c" : state == "Pressed" ? "#484848" : state == "Disabled" ? "#444444" : "#525252");
                resources["ButtonBorderBrush" + state] = Clear;
                resources["ButtonForeground" + state] = state == "Disabled" ? Dim : Text;
                resources["ComboBoxBackground" + state] = Brush(state == "PointerOver" ? "#2e2e2e" : "#292929");
                resources["ComboBoxBorderBrush" + state] = Brush(state == "PointerOver" ? "#666666" : "#555555");
            }
            resources["ControlCornerRadius"] = new CornerRadius(4);
        }

        public static TextBlock Label(string text, bool dim = false, double size = 13) => new TextBlock
        {
            Text = text, Foreground = dim ? Dim : Text, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
        };

        public static TextBlock Title(string text) => new TextBlock { Text = text, Foreground = Text, FontSize = 14, FontWeight = FontWeight.SemiBold };

        public static StackPanel Row(params Control[] children)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.AddRange(children);
            return row;
        }

        public static StackPanel Column(double spacing, params Control[] children)
        {
            var column = new StackPanel { Spacing = spacing };
            column.Children.AddRange(children);
            return column;
        }

        public static Border Section(string title, params Control[] children)
        {
            var column = Column(10, children);
            if (title != null) column.Children.Insert(0, Title(title));
            return new Border { Background = Card, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 12), Child = column };
        }

        public static Grid Field(string label, Control control, double labelWidth = 130)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(labelWidth.ToString(CultureInfo.InvariantCulture) + ",*") };
            grid.Children.Add(Label(label));
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
            return grid;
        }

        public static CheckBox Check(string label, bool value, Action<bool> changed)
        {
            var check = new CheckBox { Content = label, IsChecked = value, Foreground = Text, FontSize = 13 };
            check.IsCheckedChanged += (_, _) => changed(check.IsChecked == true);
            return check;
        }

        public static NumericUpDown Number(double value, double minimum, double maximum, Action<double> changed)
        {
            var number = new NumericUpDown
            {
                Value = (decimal)Math.Clamp(value, minimum, maximum), Minimum = (decimal)minimum, Maximum = (decimal)maximum, Increment = 1, FormatString = "0",
                Width = 130, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 13
            };
            number.ValueChanged += (_, _) => { if (number.Value != null) changed((double)number.Value.Value); };
            return number;
        }

        public static TextBox Box(string value, Action<string> changed, string hint = null)
        {
            var box = new TextBox { Text = value ?? "", PlaceholderText = hint, FontSize = 13 };
            box.TextChanged += (_, _) => changed(box.Text ?? "");
            return box;
        }

        public static ComboBox Choice(int value, Action<int> changed, params string[] choices)
        {
            var choice = new ComboBox { ItemsSource = choices, SelectedIndex = Math.Clamp(value, 0, choices.Length - 1), FontSize = 13, MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Left };
            choice.SelectionChanged += (_, _) => { if (choice.SelectedIndex >= 0) changed(choice.SelectedIndex); };
            return choice;
        }

        public static Button Press(string label, Action pressed, bool primary = false)
        {
            var button = new Button { Content = label, FontSize = 13, Padding = new Thickness(14, 6) };
            if (primary)
            {
                button.FontWeight = FontWeight.SemiBold;
                button.Resources["ButtonBackground"] = Accent;
                button.Resources["ButtonBackgroundPointerOver"] = Brush("#8fbde2");
                button.Resources["ButtonBackgroundPressed"] = Brush("#6a9cc4");
                foreach (string state in new[] { "", "PointerOver", "Pressed" }) button.Resources["ButtonForeground" + state] = Brush("#1c1c1c");
            }
            button.Click += (_, _) => pressed();
            return button;
        }
    }
}
