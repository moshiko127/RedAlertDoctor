using System.Globalization;
using System.Xml.Linq;
using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;
using Xunit;

namespace RedAlertDoctor.Tests;

public class LocalizationAndThemeTests
{
    private static readonly XNamespace XamlX = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void LocalizationResolver_AutoDetectsHebrewRussianAndFallsBackToEnglish()
    {
        Assert.Equal(AppLanguage.Hebrew, LocalizationResolver.ResolveLanguage(AppLanguage.Auto, new CultureInfo("he-IL")));
        Assert.Equal(AppLanguage.Russian, LocalizationResolver.ResolveLanguage(AppLanguage.Auto, new CultureInfo("ru-RU")));
        Assert.Equal(AppLanguage.English, LocalizationResolver.ResolveLanguage(AppLanguage.Auto, new CultureInfo("en-US")));
        Assert.Equal(AppLanguage.English, LocalizationResolver.ResolveLanguage(AppLanguage.Auto, new CultureInfo("de-DE")));

        // Explicit user selection overrides OS culture
        Assert.Equal(AppLanguage.Russian, LocalizationResolver.ResolveLanguage(AppLanguage.Russian, new CultureInfo("he-IL")));
        Assert.Equal(AppLanguage.English, LocalizationResolver.ResolveLanguage(AppLanguage.English, new CultureInfo("ru-RU")));
        Assert.Equal(AppLanguage.Hebrew, LocalizationResolver.ResolveLanguage(AppLanguage.Hebrew, new CultureInfo("en-US")));

        // RTL check
        Assert.True(LocalizationResolver.IsRightToLeft(AppLanguage.Hebrew));
        Assert.False(LocalizationResolver.IsRightToLeft(AppLanguage.English));
        Assert.False(LocalizationResolver.IsRightToLeft(AppLanguage.Russian));
    }

    [Fact]
    public void LocalizationResolver_ResolvesSystemDarkAndLightThemesCorrectly()
    {
        Assert.True(LocalizationResolver.ResolveIsDarkTheme(AppThemeMode.Dark, () => true));
        Assert.False(LocalizationResolver.ResolveIsDarkTheme(AppThemeMode.Light, () => false));
        Assert.False(LocalizationResolver.ResolveIsDarkTheme(AppThemeMode.System, () => true));  // Windows Light -> Light
        Assert.True(LocalizationResolver.ResolveIsDarkTheme(AppThemeMode.System, () => false));  // Windows Dark -> Dark
    }

    [Fact]
    public void AllLanguageDictionariesHaveIdenticalKeys()
    {
        var appDir = FindAppDirectory();
        var enKeys = LoadResourceKeys(Path.Combine(appDir, "Localization", "Strings.en.xaml"));
        var heKeys = LoadResourceKeys(Path.Combine(appDir, "Localization", "Strings.he.xaml"));
        var ruKeys = LoadResourceKeys(Path.Combine(appDir, "Localization", "Strings.ru.xaml"));

        Assert.NotEmpty(enKeys);
        Assert.Equal(enKeys, heKeys);
        Assert.Equal(enKeys, ruKeys);
    }

    [Fact]
    public void DarkAndLightPalettesHaveIdenticalBrushKeys()
    {
        var appDir = FindAppDirectory();
        var darkKeys = LoadResourceKeys(Path.Combine(appDir, "Themes", "Palette.Dark.xaml"));
        var lightKeys = LoadResourceKeys(Path.Combine(appDir, "Themes", "Palette.Light.xaml"));

        Assert.NotEmpty(darkKeys);
        Assert.Equal(darkKeys, lightKeys);
    }

    private static HashSet<string> LoadResourceKeys(string xamlPath)
    {
        var doc = XDocument.Load(xamlPath);
        return doc.Root!
            .Elements()
            .Select(e => e.Attribute(XamlX + "Key")?.Value)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k!)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string FindAppDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "RedAlertDoctor.App");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate src/RedAlertDoctor.App from test output directory.");
    }
}
