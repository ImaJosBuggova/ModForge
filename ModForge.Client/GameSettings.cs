using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework.Input;
using ModForge.Core;

namespace ModForge.Client;

public enum ShadowQualityLevel { None, Low, Medium, High }
public enum TextureQualityLevel { Low, Medium, High }
public enum WindowMode { Windowed, Borderless, Fullscreen }

public class GameSettings
{
    public const float DefaultSensitivity = 0.002f;
    public const float MinSensitivity = 0.0005f;
    public const float MaxSensitivity = 0.01f;
    public const string DefaultUsername = "Player";
    public const int MaxUsernameLength = 24;
    public const int DefaultMaxClientUps = 30;
    public const int MaxClientUpsLimit = 120;
    public const int DefaultMaxFps = 120;
    public const int DefaultUpdateDistance = 15;
    public static ReadOnlySpan<int> UpsOptions => [20, 30, 45];
    public static ReadOnlySpan<int> FpsOptions => [30, 60, 120];

    public float MouseSensitivity { get; set; } = DefaultSensitivity;
    public int RenderDistance { get; set; } = WorldSettings.MinRenderDistance;
    public int UpdateDistance { get; set; } = DefaultUpdateDistance;
    public int ResolutionWidth { get; set; } = 1920;
    public int ResolutionHeight { get; set; } = 1080;
    public WindowMode WindowMode { get; set; } = WindowMode.Windowed;
    public string GraphicsDevice { get; set; } = "";
    private int maxClientUps = DefaultMaxClientUps;
    public int MaxClientUps
    {
        get => maxClientUps;
        set => maxClientUps = NearestRate(value, UpsOptions);
    }
    private int maxFps = DefaultMaxFps;
    public int MaxFps
    {
        get => maxFps;
        set => maxFps = NearestRate(value, FpsOptions);
    }

    private static int NearestRate(int value, ReadOnlySpan<int> options)
    {
        int nearest = options[0];
        foreach (int rate in options)
            if (Math.Abs((long)value - rate) < Math.Abs((long)value - nearest)) nearest = rate;
        return nearest;
    }
    public bool VSync { get; set; } = true;
    private int antiAliasingSamples;
    public int AntiAliasingSamples
    {
        get => antiAliasingSamples;
        set => antiAliasingSamples = value is 2 or 4 or 8 ? value : 0;
    }
    private bool ambientOcclusion = true;
    public bool AmbientOcclusion
    {
        get => ambientOcclusion;
        set
        {
            if (ambientOcclusion == value) return;
            ambientOcclusion = value;
            if (ReferenceEquals(this, Current)) AmbientOcclusionChanged?.Invoke();
        }
    }
    private ShadowQualityLevel shadowQuality = ShadowQualityLevel.High;
    public ShadowQualityLevel ShadowQuality
    {
        get => shadowQuality;
        set => shadowQuality = Enum.IsDefined(value) ? value : ShadowQualityLevel.High;
    }
    private TextureQualityLevel textureQuality = TextureQualityLevel.High;
    public TextureQualityLevel TextureQuality
    {
        get => textureQuality;
        set
        {
            var quality = Enum.IsDefined(value) ? value : TextureQualityLevel.High;
            if (textureQuality == quality) return;
            textureQuality = quality;
            TextureQualityChanged?.Invoke(quality);
        }
    }

    [JsonIgnore]
    public bool SunShadows
    {
        get => ShadowQuality != ShadowQualityLevel.None;
        set => ShadowQuality = value ? ShadowQualityLevel.High : ShadowQualityLevel.None;
    }

    public string Username { get; set; } = DefaultUsername;
    public Dictionary<string, string> Bindings { get; set; } = new();

    public static GameSettings Current { get; private set; } = new();
    public static event Action<TextureQualityLevel> TextureQualityChanged;
    public static event Action AmbientOcclusionChanged;
    public static string LastError { get; private set; }
    private static readonly string SettingsPath = Path.Combine(SettingsDirectory(), "ModForge", "client-settings.json");

    internal static string SettingsDirectory()
    {
        string configured = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrEmpty(configured) && Path.IsPathRooted(configured))
            return configured;
        string directory = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return string.IsNullOrEmpty(directory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config") : directory;
    }

    public static void Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                Current = JsonSerializer.Deserialize<GameSettings>(json) ?? new();
                using var document = JsonDocument.Parse(json);
                if (!document.RootElement.TryGetProperty(nameof(ShadowQuality), out _) &&
                    document.RootElement.TryGetProperty(nameof(SunShadows), out var legacyShadows) &&
                    legacyShadows.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    Current.SunShadows = legacyShadows.GetBoolean();
            }
            Current.MouseSensitivity = float.IsFinite(Current.MouseSensitivity)
                ? Math.Clamp(Current.MouseSensitivity, MinSensitivity, MaxSensitivity) : DefaultSensitivity;
            Current.RenderDistance = Math.Clamp(Current.RenderDistance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
            Current.UpdateDistance = Math.Clamp(Current.UpdateDistance, WorldSettings.MinRenderDistance, WorldSettings.MaxRenderDistance);
            if (Current.ResolutionWidth is < 640 or > 7680 || Current.ResolutionHeight is < 360 or > 4320)
            {
                Current.ResolutionWidth = 1920;
                Current.ResolutionHeight = 1080;
            }
            if (!Enum.IsDefined(Current.WindowMode)) Current.WindowMode = WindowMode.Windowed;
            Current.GraphicsDevice ??= "";
            if (!Enum.IsDefined(Current.ShadowQuality)) Current.ShadowQuality = ShadowQualityLevel.High;
            if (!Enum.IsDefined(Current.TextureQuality)) Current.TextureQuality = TextureQualityLevel.High;
            Current.Username = NormalizeUsername(Current.Username);
            if (Current.Bindings != null)
            {
                foreach (var binding in Current.Bindings)
                {
                    if (!InputManager.Bindings.ContainsKey(binding.Key) || binding.Value == null) continue;
                    if (binding.Value.StartsWith("Key:") &&
                        Enum.TryParse<Keys>(binding.Value[4..], out var key) &&
                        Enum.IsDefined(key) && key != Keys.None && key != Keys.Escape && key != Keys.Tab && key != Keys.F)
                        InputManager.Bindings[binding.Key] = key;
                    else if (binding.Value.StartsWith("Mouse:") &&
                        Enum.TryParse<MouseButton>(binding.Value[6..], out var button) && Enum.IsDefined(button))
                        InputManager.Bindings[binding.Key] = button;
                }
            }
            Current.Bindings = new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Current = new();
            LastError = "Could not load settings";
            Console.WriteLine($"Could not load settings: {exception.Message}");
        }
    }

    public static void Save()
    {
        Current.Username = NormalizeUsername(Current.Username);
        Current.Bindings = new();
        foreach (var binding in InputManager.Bindings)
            Current.Bindings[binding.Key] = binding.Value is Keys key ? $"Key:{key}" : $"Mouse:{binding.Value}";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            LastError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LastError = "Could not save settings";
            Console.WriteLine($"Could not save settings: {exception.Message}");
        }
    }

    public static string NormalizeUsername(string username)
    {
        username = username?.Trim();
        if (string.IsNullOrEmpty(username) || username.Length > MaxUsernameLength)
            return DefaultUsername;
        foreach (char character in username)
            if (char.IsControl(character) || char.IsSurrogate(character))
                return DefaultUsername;
        return username;
    }

    public static void Rebind(string action, object value)
    {
        object previous = InputManager.Bindings[action];
        foreach (var binding in InputManager.Bindings)
        {
            if (binding.Key != action && Equals((object)binding.Value, value))
            {
                InputManager.Bindings[binding.Key] = previous;
                break;
            }
        }
        InputManager.Bindings[action] = value;
        Save();
    }
}