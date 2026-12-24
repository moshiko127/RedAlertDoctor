using System.Windows;
using Microsoft.Win32;
using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;

namespace RedAlertDoctor.App.Services;

public static class ThemeAndLocalizationManager
{
    private const string PaletteMarker = "Themes/Palette.";
    private const string StringsMarker = "Localization/Strings.";

    public static AppLanguage ActiveLanguage { get; private set; } = AppLanguage.English;
    public static AppThemeMode ConfiguredTheme { get; private set; } = AppThemeMode.System;
    public static bool IsDarkTheme { get; private set; } = true;

    public static event Action? ThemeOrLanguageChanged;

    private static bool _systemHooked;

    public static void Initialize(DoctorSettings settings, AppLanguage? overrideLanguage = null, AppThemeMode? overrideTheme = null)
    {
        ApplyLanguage(overrideLanguage ?? settings.Language);
        ApplyTheme(overrideTheme ?? settings.Theme);

        if (!_systemHooked)
        {
            _systemHooked = true;
            SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        }
    }

    public static void ApplyLanguage(AppLanguage configured)
    {
        var resolved = LocalizationResolver.ResolveLanguage(configured);
        ActiveLanguage = resolved;

        var code = resolved switch
        {
            AppLanguage.Hebrew => "he",
            AppLanguage.Russian => "ru",
            _ => "en"
        };

        SwapMergedDictionary(StringsMarker, new Uri($"Localization/Strings.{code}.xaml", UriKind.Relative));

        var flow = LocalizationResolver.IsRightToLeft(resolved)
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;

        if (Application.Current is not null)
        {
            foreach (Window win in Application.Current.Windows)
            {
                win.FlowDirection = flow;
            }
        }

        ThemeOrLanguageChanged?.Invoke();
    }

    public static void ApplyTheme(AppThemeMode mode)
    {
        ConfiguredTheme = mode;
        IsDarkTheme = LocalizationResolver.ResolveIsDarkTheme(mode);

        var file = IsDarkTheme ? "Themes/Palette.Dark.xaml" : "Themes/Palette.Light.xaml";
        SwapMergedDictionary(PaletteMarker, new Uri(file, UriKind.Relative));

        ThemeOrLanguageChanged?.Invoke();
    }

    public static void ApplyWindowFlowDirection(Window window)
    {
        window.FlowDirection = LocalizationResolver.IsRightToLeft(ActiveLanguage)
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;
    }

    public static string Loc(string key)
    {
        if (Application.Current?.TryFindResource(key) is string s)
            return s;
        return key;
    }

    public static string LocFmt(string key, params object[] args)
    {
        var template = Loc(key);
        try { return string.Format(template, args); }
        catch { return template; }
    }

    private static void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (ConfiguredTheme != AppThemeMode.System) return;
        Application.Current?.Dispatcher.BeginInvoke(() => ApplyTheme(AppThemeMode.System));
    }

    private static void SwapMergedDictionary(string marker, Uri newUri)
    {
        var app = Application.Current;
        if (app is null) return;

        var merged = app.Resources.MergedDictionaries;
        int existingIdx = -1;
        for (int i = 0; i < merged.Count; i++)
        {
            var src = merged[i].Source?.OriginalString ?? "";
            if (src.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                existingIdx = i;
                break;
            }
        }

        var nextDict = new ResourceDictionary { Source = newUri };
        if (existingIdx >= 0)
            merged[existingIdx] = nextDict;
        else
            merged.Add(nextDict);
    }
}
