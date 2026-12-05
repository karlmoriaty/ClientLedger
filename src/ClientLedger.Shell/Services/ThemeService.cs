using System.Collections;
using System.Windows;
using System.Windows.Media;

namespace ClientLedger.Shell.Services;

public static class ThemeService
{
    public const string LightMode = "light";
    public const string DarkMode = "dark";

    private static readonly Uri LightPaletteUri =
        new("/ClientLedger.Shell;component/Themes/Tokens.xaml", UriKind.Relative);

    private static readonly Uri DarkPaletteUri =
        new("/ClientLedger.Shell;component/Themes/DarkTokens.xaml", UriKind.Relative);

    public static void Apply(string? mode)
    {
        if (Application.Current is null)
        {
            return;
        }

        var palette = new ResourceDictionary
        {
            Source = string.Equals(mode, DarkMode, StringComparison.OrdinalIgnoreCase)
                ? DarkPaletteUri
                : LightPaletteUri
        };

        foreach (DictionaryEntry entry in palette)
        {
            if (entry.Value is not SolidColorBrush sourceBrush)
            {
                continue;
            }

            if (Application.Current.TryFindResource(entry.Key) is SolidColorBrush targetBrush && !targetBrush.IsFrozen)
            {
                targetBrush.Color = sourceBrush.Color;
            }
        }
    }
}