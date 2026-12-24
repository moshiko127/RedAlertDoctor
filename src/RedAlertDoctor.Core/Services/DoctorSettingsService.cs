using System.Text.Json;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class DoctorSettingsService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _settingsPath;

    public DoctorSettingsService(string? appDataRoot = null)
    {
        var root = appDataRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RedAlertDoctor");
        Directory.CreateDirectory(root);
        _settingsPath = Path.Combine(root, "settings.json");
    }

    public string AppDataRoot => Path.GetDirectoryName(_settingsPath)!;

    public DoctorSettings Load()
    {
        if (!File.Exists(_settingsPath))
            return new DoctorSettings();

        try
        {
            return JsonSerializer.Deserialize<DoctorSettings>(File.ReadAllText(_settingsPath))
                ?? new DoctorSettings();
        }
        catch
        {
            return new DoctorSettings();
        }
    }

    public void Save(DoctorSettings settings)
    {
        Directory.CreateDirectory(AppDataRoot);
        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, JsonOpts));
    }
}
