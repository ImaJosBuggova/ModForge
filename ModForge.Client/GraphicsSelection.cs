using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Globalization;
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
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GetStringIndexed(uint name, uint index);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GetInteger(uint name, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int QueryCurrentRenderer(int attribute, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);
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

    internal static IReadOnlyList<int> SupportedMultisampleCounts(Microsoft.Xna.Framework.Graphics.GraphicsAdapter adapter)
    {
        var counts = new List<int> { 0 };
        foreach (int requested in new[] { 2, 4, 8 })
        {
            try
            {
                adapter.QueryRenderTargetFormat(Microsoft.Xna.Framework.Graphics.GraphicsProfile.HiDef,
                    Microsoft.Xna.Framework.Graphics.SurfaceFormat.Color, Microsoft.Xna.Framework.Graphics.DepthFormat.Depth24,
                    requested, out _, out _, out int selected);
                if (selected == requested) counts.Add(requested);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                // The device or driver may not expose multisample support for this format.
            }
        }
        return counts;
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

    internal static (int usedKiB, int totalKiB)? VideoMemory()
    {
        string library = OperatingSystem.IsWindows() ? "opengl32.dll" :
            OperatingSystem.IsMacOS() ? "/System/Library/Frameworks/OpenGL.framework/OpenGL" : "libGL.so.1";
        if (!NativeLibrary.TryLoad(library, out var handle)) return null;
        try
        {
            if (LinuxMesaVideoMemory(handle) is { } mesaMemory) return mesaMemory;
            if (!NativeLibrary.TryGetExport(handle, "glGetString", out var stringFunction) ||
                !NativeLibrary.TryGetExport(handle, "glGetIntegerv", out var integerFunction)) return null;
            var getString = Marshal.GetDelegateForFunctionPointer<GetString>(stringFunction);
            var getInteger = Marshal.GetDelegateForFunctionPointer<GetInteger>(integerFunction);
            string vendor = Marshal.PtrToStringAnsi(getString(0x1F00));
            if (vendor == null || !vendor.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return null;
            string version = Marshal.PtrToStringAnsi(getString(0x1F02));
            if (string.IsNullOrEmpty(version)) return null;
            bool supported = false;
            if (version[0] >= '3' && version[0] <= '9')
            {
                if (!NativeLibrary.TryGetExport(handle, "glGetStringi", out var indexedFunction))
                {
                    if (!OperatingSystem.IsWindows() ||
                        !NativeLibrary.TryGetExport(handle, "wglGetProcAddress", out var procFunction)) return null;
                    indexedFunction = Marshal.GetDelegateForFunctionPointer<GetProcAddress>(procFunction)("glGetStringi");
                    if (indexedFunction == IntPtr.Zero || indexedFunction == new IntPtr(1) ||
                        indexedFunction == new IntPtr(2) || indexedFunction == new IntPtr(3) ||
                        indexedFunction == new IntPtr(-1)) return null;
                }
                var getIndexed = Marshal.GetDelegateForFunctionPointer<GetStringIndexed>(indexedFunction);
                getInteger(0x821D, out int count);
                for (uint i = 0; i < count; i++)
                    if (Marshal.PtrToStringAnsi(getIndexed(0x1F03, i)) == "GL_NVX_gpu_memory_info")
                    {
                        supported = true;
                        break;
                    }
            }
            else
            {
                string extensions = Marshal.PtrToStringAnsi(getString(0x1F03));
                supported = extensions != null && Array.IndexOf(extensions.Split(' '), "GL_NVX_gpu_memory_info") >= 0;
            }
            if (!supported) return null;
            getInteger(0x9048, out int total);
            getInteger(0x9049, out int free);
            return total > 0 && free >= 0 && free <= total ? (total - free, total) : null;
        }
        finally { NativeLibrary.Free(handle); }
    }

    private static (int usedKiB, int totalKiB)? LinuxMesaVideoMemory(IntPtr glLibrary)
    {
        if (!OperatingSystem.IsLinux() ||
            !NativeLibrary.TryGetExport(glLibrary, "glXQueryCurrentRendererIntegerMESA", out var function)) return null;
        var query = Marshal.GetDelegateForFunctionPointer<QueryCurrentRenderer>(function);
        if (query(0x8183, out uint vendor) == 0 || vendor != 0x1002 ||
            query(0x8184, out uint device) == 0) return null;
        try
        {
            string match = null;
            foreach (string card in Directory.EnumerateDirectories("/sys/class/drm", "card*"))
            {
                if (!Regex.IsMatch(Path.GetFileName(card), @"^card[0-9]+$")) continue;
                string path = Path.Combine(card, "device");
                string vendorText = File.ReadAllText(Path.Combine(path, "vendor")).Trim();
                string deviceText = File.ReadAllText(Path.Combine(path, "device")).Trim();
                if (!vendorText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                    !deviceText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                    !uint.TryParse(vendorText.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint cardVendor) ||
                    !uint.TryParse(deviceText.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint cardDevice) ||
                    cardVendor != vendor || cardDevice != device) continue;
                if (match != null) return null;
                match = path;
            }
            if (match == null || !long.TryParse(File.ReadAllText(Path.Combine(match, "mem_info_vram_used")),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out long used) ||
                !long.TryParse(File.ReadAllText(Path.Combine(match, "mem_info_vram_total")),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out long total) ||
                total <= 0 || used < 0 || used > total || total / 1024 > int.MaxValue) return null;
            return ((int)(used / 1024), (int)(total / 1024));
        }
        catch (IOException exception) { Console.Error.WriteLine($"GPU memory query failed: {exception.Message}"); }
        catch (UnauthorizedAccessException exception) { Console.Error.WriteLine($"GPU memory query failed: {exception.Message}"); }
        return null;
    }
}
