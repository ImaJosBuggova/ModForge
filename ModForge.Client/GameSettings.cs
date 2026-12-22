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

public class GameSettings
{
    public const float DefaultSensitivity = 0.003f;
    public const float MinSensitivity = 0.0005f;
    public const float MaxSensitivity = 0.01f;
    public const string DefaultUsername = "Player";
    public const int MaxUsernameLength = 24;
    public const int DefaultLightDistance = 3;
    public const int MaxLightDistance = 20;
    public const int DefaultMaxClientUps = 10;
    public const int MaxClientUpsLimit = 120;

    public float MouseSensitivity { get; set; } = DefaultSensitivity;
    public int RenderDistance { get; set; } = WorldSettings.MinRenderDistance;
    private int maxClientUps = DefaultMaxClientUps;
    public int MaxClientUps
    {
        get => maxClientUps;
        set => maxClientUps = Math.Clamp(value, 1, MaxClientUpsLimit);
    }
    private int lightDistance = DefaultLightDistance;
    public int LightDistance
    {
        get => lightDistance;
        set => lightDistance = Math.Clamp(value, 0, MaxLightDistance);
    }
    public bool VSync { get; set; } = true;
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
            Current.MaxClientUps = Math.Clamp(Current.MaxClientUps, 1, MaxClientUpsLimit);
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