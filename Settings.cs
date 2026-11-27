using System.Text.Json;

namespace BatteryMonitor;

internal sealed class Settings
{
    public Settings() { }
    public double UpperThreshold { get; set; } = 90;
    public double LowerThreshold { get; set; } = 15;
    public string FullBatterySound { get; set; } = @"Resources\Full Battery.wav";
    public string LowBatterySound { get; set; } = @"Resources\Low Battery.wav";
    public bool MuteAlerts { get; set; }
    public int AlertDurationSeconds { get; set; } = 30;
    public int FallbackPollSeconds { get; set; } = 60;
    public bool ShowBatteryHealth { get; set; } = true;
    public bool ShowOnStartup { get; set; } = true;

    private sealed class ConfigFile
    {
        public ConfigFile() { }
        public Settings? BatteryMonitor { get; set; }
    }

    public static Settings Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path))
            path = Path.Combine(AppContext.BaseDirectory, "Resources", "appsettings.json");
        var settings = JsonSerializer.Deserialize<ConfigFile>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })?.BatteryMonitor
            ?? throw new InvalidDataException("Missing BatteryMonitor configuration section.");

        if (!double.IsFinite(settings.LowerThreshold) || !double.IsFinite(settings.UpperThreshold) || settings.LowerThreshold < 0 || settings.UpperThreshold > 100 || settings.LowerThreshold >= settings.UpperThreshold)
            throw new InvalidDataException("Limits must satisfy 0 <= LowerThreshold < UpperThreshold <= 100.");
        if (settings.FallbackPollSeconds is < 15 or > 3600 || settings.AlertDurationSeconds is < 1 or > 300)
            throw new InvalidDataException("FallbackPollSeconds must be 15–3600; AlertDurationSeconds must be 1–300.");
        if (string.IsNullOrWhiteSpace(settings.FullBatterySound) || string.IsNullOrWhiteSpace(settings.LowBatterySound))
            throw new InvalidDataException("Sound paths must not be empty.");
        return settings;
    }

    public static string ResolveSound(string path) => Path.GetFullPath(path, AppContext.BaseDirectory);
}
