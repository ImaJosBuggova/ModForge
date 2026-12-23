using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace ModForge.Client;

internal static class GraphicsSelection
{
    internal readonly record struct Device(string Id, string Label, bool Nvidia);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GetString(uint name);
    [DllImport("libc", SetLastError = true)]
    private static extern int setenv(string name, string value, int overwrite);
    [DllImport("libc", SetLastError = true)]
    private static extern int unsetenv(string name);

    internal static IReadOnlyList<Device> Devices()
    {
        var result = new List<Device> { new("", "Automatic", false) };
        if (!OperatingSystem.IsLinux() || !Directory.Exists("/sys/class/drm")) return result;
        try
        {
            foreach (string card in Directory.EnumerateDirectories("/sys/class/drm", "card*").OrderBy(path => path))
            {
                if (!Regex.IsMatch(Path.GetFileName(card), @"^card[0-9]+$")) continue;
                string path = Path.Combine(card, "device");
                var target = Directory.ResolveLinkTarget(path, true);
                if (target == null) continue;
                string id = target.Name;
                if (!Regex.IsMatch(id, @"^[0-9a-fA-F]{4}:[0-9a-fA-F]{2}:[0-9a-fA-F]{2}\.[0-7]$")) continue;
                string vendor = File.ReadAllText(Path.Combine(path, "vendor")).Trim();
                string label = vendor switch { "0x10de" => "NVIDIA", "0x1002" => "AMD", "0x8086" => "Intel", _ => "GPU" };
                result.Add(new(id, $"{label} {id[5..]}", vendor == "0x10de"));
            }
        }
        catch (IOException exception) { Console.Error.WriteLine($"GPU enumeration failed: {exception.Message}"); }
        catch (UnauthorizedAccessException exception) { Console.Error.WriteLine($"GPU enumeration failed: {exception.Message}"); }
        return result;
    }

    internal static void ApplyStartupSelection(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        var devices = Devices();
        var selected = devices.FirstOrDefault(device => device.Id == id);
        if (selected.Id != id)
        {
            Console.Error.WriteLine($"Selected GPU {id} is unavailable; using the system default.");
            return;
        }
        SetNativeEnvironment("DRI_PRIME", "pci-" + id.Replace(':', '_').Replace('.', '_'));
        if (selected.Nvidia)
        {
            SetNativeEnvironment("__NV_PRIME_RENDER_OFFLOAD", "1");
            SetNativeEnvironment("__GLX_VENDOR_LIBRARY_NAME", "nvidia");
        }
        else
        {
            SetNativeEnvironment("__NV_PRIME_RENDER_OFFLOAD", null);
            SetNativeEnvironment("__GLX_VENDOR_LIBRARY_NAME", null);
        }
    }

    private static void SetNativeEnvironment(string name, string value)
    {
        int result = value == null ? unsetenv(name) : setenv(name, value, 1);
        if (result != 0) throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Could not set {name}");
        Environment.SetEnvironmentVariable(name, value);
    }

    internal static string ActiveRenderer()
    {
        string library = OperatingSystem.IsWindows() ? "opengl32.dll" :
            OperatingSystem.IsMacOS() ? "/System/Library/Frameworks/OpenGL.framework/OpenGL" : "libGL.so.1";
        if (!NativeLibrary.TryLoad(library, out var handle)) return "Unavailable";
        try
        {
            if (!NativeLibrary.TryGetExport(handle, "glGetString", out var function)) return "Unavailable";
            var getString = Marshal.GetDelegateForFunctionPointer<GetString>(function);
            return Marshal.PtrToStringAnsi(getString(0x1F01)) ?? "Unavailable";
        }
        finally { NativeLibrary.Free(handle); }
    }
}
