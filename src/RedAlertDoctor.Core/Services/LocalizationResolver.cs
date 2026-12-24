using System.Globalization;
using Microsoft.Win32;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public static class LocalizationResolver
{
    public static AppLanguage ResolveLanguage(AppLanguage configured, CultureInfo? systemCulture = null)
    {
        if (configured != AppLanguage.Auto)
            return configured;

        var culture = systemCulture ?? CultureInfo.CurrentUICulture;
        var iso = culture.TwoLetterISOLanguageName;
        if (iso.Equals("he", StringComparison.OrdinalIgnoreCase) ||
            iso.Equals("iw", StringComparison.OrdinalIgnoreCase))
            return AppLanguage.Hebrew;

        if (iso.Equals("ru", StringComparison.OrdinalIgnoreCase))
            return AppLanguage.Russian;

        return AppLanguage.English;
    }

    public static bool IsRightToLeft(AppLanguage resolvedLanguage) =>
        resolvedLanguage == AppLanguage.Hebrew;

    public static bool ResolveIsDarkTheme(AppThemeMode configured, Func<bool>? isSystemLightReader = null)
    {
        return configured switch
        {
            AppThemeMode.Dark => true,
            AppThemeMode.Light => false,
            _ => !(isSystemLightReader ?? ReadWindowsAppsUseLightTheme)()
        };
    }

    public static bool ReadWindowsAppsUseLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", false);
            var val = key?.GetValue("AppsUseLightTheme");
            if (val is int intVal)
                return intVal != 0;
        }
        catch { }

        // Default to Dark when registry key is absent
        return false;
    }
}
