using System.Windows;
using FocusDock.Models;

namespace FocusDock.Services;

public static class ThemeService
{
    private const string DarkThemeUri = "Resources/Theme.xaml";
    private const string LightThemeUri = "Resources/Theme.Light.xaml";

    public static void ApplyTheme(string? themeName)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var isLight = string.Equals(themeName, AppearanceSettings.ThemeLight, StringComparison.OrdinalIgnoreCase);
        var targetSource = new Uri(isLight ? LightThemeUri : DarkThemeUri, UriKind.Relative);

        var merged = app.Resources.MergedDictionaries;
        var existingThemeIndex = -1;
        for (var i = 0; i < merged.Count; i++)
        {
            var source = merged[i].Source?.OriginalString;
            if (source is not null &&
                (source.EndsWith(DarkThemeUri, StringComparison.OrdinalIgnoreCase) ||
                 source.EndsWith(LightThemeUri, StringComparison.OrdinalIgnoreCase)))
            {
                existingThemeIndex = i;
                break;
            }
        }

        var newDictionary = new ResourceDictionary { Source = targetSource };
        if (existingThemeIndex >= 0)
        {
            merged[existingThemeIndex] = newDictionary;
        }
        else
        {
            merged.Insert(0, newDictionary);
        }
    }
}
