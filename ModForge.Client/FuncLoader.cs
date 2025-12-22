using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ModForge.Client;

internal class FuncLoader
{
    private class Windows
    {
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        public static extern nint GetProcAddress(nint hModule, string procName);

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern nint LoadLibraryW(string lpszLib);
    }

    private class Linux
    {
        [DllImport("libdl.so.2")]
        public static extern nint dlopen(string path, int flags);

        [DllImport("libdl.so.2")]
        public static extern nint dlsym(nint handle, string symbol);
    }

    class OSX
    {
        [DllImport("/usr/lib/libSystem.dylib")]
        public static extern nint dlopen(string path, int flags);

        [DllImport("/usr/lib/libSystem.dylib")]
        public static extern nint dlsym(nint handle, string symbol);
    }

    private const int RTLD_LAZY = 1;

    public static nint LoadLibraryExt(string libname)
    {
        nint zero = IntPtr.Zero;
        string text = Path.GetDirectoryName(AppContext.BaseDirectory) ?? "./";
        if (CurrentPlatform.OS != OS.MacOSX)
        {
            zero = ((!Environment.Is64BitProcess) ? LoadLibrary(Path.Combine(text, "x86", libname)) : LoadLibrary(Path.Combine(text, "x64", libname)));
        }
        else
        {
            zero = LoadLibrary(Path.Combine(text, libname));
            if (zero == IntPtr.Zero)
            {
                zero = LoadLibrary(Path.Combine(text, "..", "Frameworks", libname));
            }
        }

        if (zero == IntPtr.Zero)
        {
            zero = LoadLibrary(Path.Combine(text, "runtimes", CurrentPlatform.Rid, "native", libname));
        }

        if (zero == IntPtr.Zero)
        {
            zero = LoadLibrary(Path.Combine(text, libname));
        }

        if (zero == IntPtr.Zero)
        {
            zero = LoadLibrary(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, libname));
        }

        if (zero == IntPtr.Zero)
        {
            zero = LoadLibrary(libname);
        }

        if (zero == IntPtr.Zero)
        {
            throw new Exception("Failed to load library: " + libname);
        }

        return zero;
    }

    public static nint LoadLibrary(string libname)
    {
        if (CurrentPlatform.OS == OS.Windows)
        {
            return Windows.LoadLibraryW(libname);
        }

        if (CurrentPlatform.OS == OS.MacOSX)
        {
            return OSX.dlopen(libname, 1);
        }

        return Linux.dlopen(libname, 1);
    }

    public static T LoadFunction<T>(nint library, string function, bool throwIfNotFound = false)
    {
        nint zero = CurrentPlatform.OS == OS.Windows ? Windows.GetProcAddress(library, function) : CurrentPlatform.OS != OS.MacOSX ? Linux.dlsym(library, function) : OSX.dlsym(library, function);
        if (zero == IntPtr.Zero)
        {
            if (throwIfNotFound)
            {
                throw new EntryPointNotFoundException(function);
            }

            return default;
        }

        return Marshal.GetDelegateForFunctionPointer<T>(zero);
    }
}
internal static class CurrentPlatform
{
    private static bool _init;

    private static OS _os;

    public static OS OS
    {
        get
        {
            Init();
            return _os;
        }
    }

    public static string Rid
    {
        get
        {
            if (OS == OS.Windows && Environment.Is64BitProcess)
            {
                return "win-x64";
            }

            if (OS == OS.Windows && !Environment.Is64BitProcess)
            {
                return "win-x86";
            }

            if (OS == OS.Linux)
            {
                return "linux-x64";
            }

            if (OS == OS.MacOSX)
            {
                return "osx";
            }

            return "unknown";
        }
    }

    [DllImport("libc")]
    private static extern int uname(nint buf);

    private static void Init()
    {
        if (_init)
        {
            return;
        }

        switch (Environment.OSVersion.Platform)
        {
            case PlatformID.Win32S:
            case PlatformID.Win32Windows:
            case PlatformID.Win32NT:
            case PlatformID.WinCE:
                _os = OS.Windows;
                break;
            case PlatformID.MacOSX:
                _os = OS.MacOSX;
                break;
            case PlatformID.Unix:
                {
                    _os = OS.MacOSX;
                    nint num = IntPtr.Zero;
                    try
                    {
                        num = Marshal.AllocHGlobal(8192);
                        if (uname(num) == 0 && Marshal.PtrToStringAnsi(num) == "Linux")
                        {
                            _os = OS.Linux;
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (num != IntPtr.Zero)
                        {
                            Marshal.FreeHGlobal(num);
                        }
                    }

                    break;
                }
            default:
                _os = OS.Unknown;
                break;
        }

        _init = true;
    }
}

internal enum OS
{
    Windows,
    Linux,
    MacOSX,
    Unknown
}