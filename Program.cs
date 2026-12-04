using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace PoiLiveText
{
    static class Program
    {
        [STAThread]
        public static int Main(string[] args) => AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }

    sealed class App : Application
    {
        public override void Initialize()
        {
            RequestedThemeVariant = ThemeVariant.Dark;
            var theme = new FluentTheme();
            theme.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = Look.AccentColor, RegionColor = Look.BackColor };
            Styles.Add(theme);
            Look.Resources(Resources);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new MainWindow(desktop.Args ?? new string[0]);
            base.OnFrameworkInitializationCompleted();
        }
    }
}
