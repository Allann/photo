using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Photo.Library.Host;

/// <summary>Small OS integration helpers (process launching, shell, wallpaper).</summary>
public static partial class Platform
{
    /// <summary>Start a detached process.</summary>
    public static void Spawn(string fileName, IEnumerable<string> args, string? rawArguments = null)
    {
        var psi = new ProcessStartInfo(fileName) { UseShellExecute = false, CreateNoWindow = true };
        if (rawArguments is not null) psi.Arguments = rawArguments;
        else foreach (var a in args) psi.ArgumentList.Add(a);
        try { Process.Start(psi)?.Dispose(); }
        catch (Exception e) { throw new PhotoLibraryException(e.Message); }
    }

    /// <summary>Run a process and capture stdout; null when it cannot be started or fails.</summary>
    public static string? RunCapture(string fileName, IEnumerable<string> args, int timeoutMs = 30_000)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return null;
            var stdout = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(true); } catch { }
                return null;
            }
            return p.ExitCode == 0 ? stdout.Result : null;
        }
        catch { return null; }
    }

    static (int ExitCode, string StdErr) Run(string fileName, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new PhotoLibraryException($"Failed to start {fileName}");
        _ = p.StandardOutput.ReadToEndAsync();
        var err = p.StandardError.ReadToEndAsync();
        p.WaitForExit();
        return (p.ExitCode, err.Result);
    }

    /// <summary>Open a file, folder or URL with the system default handler.</summary>
    public static void OpenWithDefault(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) throw new PhotoLibraryException("Missing path");
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
            else if (OperatingSystem.IsMacOS())
                Spawn("open", [target]);
            else
                Spawn("xdg-open", [target]);
        }
        catch (PhotoLibraryException) { throw; }
        catch (Exception e) { throw new PhotoLibraryException(e.Message); }
    }

    public static void OpenFilesWithApp(List<string> filePaths, string appPath)
    {
        var files = filePaths.Where(p => !string.IsNullOrEmpty(p)).ToList();
        if (files.Count == 0 || string.IsNullOrEmpty(appPath)) throw new PhotoLibraryException("Missing file path or app path");
        if (OperatingSystem.IsMacOS()) Spawn("open", ["-a", appPath, .. files]);
        else Spawn(appPath, files);
    }

    /// <summary>Resolve a Windows .lnk shortcut to its target path.</summary>
    public static string? ResolveShortcut(string lnkPath)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return null;
            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic shortcut = shell.CreateShortcut(lnkPath);
                string target = shortcut.TargetPath;
                Marshal.FinalReleaseComObject(shortcut);
                return string.IsNullOrWhiteSpace(target) ? null : target;
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }
        catch { return null; }
    }

    /// <summary>macOS: produce a JPEG thumbnail with the built-in sips tool.</summary>
    public static byte[]? ThumbnailWithSips(string path, int size)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        var temp = Path.Combine(Path.GetTempPath(), $"thumb_{Guid.NewGuid():N}.jpg");
        try
        {
            var (code, _) = Run("sips", ["--resampleHeight", size.ToString(), "-s", "format", "jpeg", path, "--out", temp]);
            return code == 0 && File.Exists(temp) ? File.ReadAllBytes(temp) : null;
        }
        catch { return null; }
        finally { try { File.Delete(temp); } catch { } }
    }

    // ------------------------------------------------------------------------------------
    // Desktop wallpaper
    // ------------------------------------------------------------------------------------

    public static Task SetDesktopWallpaper(string source)
    {
        if (OperatingSystem.IsWindows()) return RunSta(() => SetWallpaperWindows(source));
        if (OperatingSystem.IsMacOS()) return Task.Run(() => SetWallpaperMac(source));
        return Task.Run(() => SetWallpaperLinux(source));
    }

    static Task RunSta(Action action)
    {
        var tcs = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            try { action(); tcs.SetResult(); }
            catch (Exception e) { tcs.SetException(e); }
        });
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint monitorIndex);
        uint GetMonitorDevicePathCount();
        Rect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    class DesktopWallpaperClass;

    static void SetWallpaperWindows(string source)
    {
        IDesktopWallpaper wallpaper;
        try { wallpaper = (IDesktopWallpaper)new DesktopWallpaperClass(); }
        catch (Exception e) { throw new PhotoLibraryException($"Windows desktop wallpaper service is unavailable: {e.Message}"); }
        try
        {
            uint count;
            try { count = wallpaper.GetMonitorDevicePathCount(); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to enumerate Windows displays: {e.Message}"); }
            string? primary = null;
            for (uint i = 0; i < count && primary is null; i++)
            {
                try
                {
                    var id = wallpaper.GetMonitorDevicePathAt(i);
                    var rect = wallpaper.GetMonitorRECT(id);
                    if (rect.Left <= 0 && rect.Right > 0 && rect.Top <= 0 && rect.Bottom > 0) primary = id;
                }
                catch { }
            }
            if (primary is null) throw new PhotoLibraryException("Windows could not find the primary display");
            try { wallpaper.SetWallpaper(primary, source); }
            catch (Exception e) { throw new PhotoLibraryException($"Windows could not set the desktop wallpaper: {e.Message}"); }
        }
        finally { Marshal.FinalReleaseComObject(wallpaper); }
    }

    static void SetWallpaperMac(string source)
    {
        var escaped = source.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var (code, err) = Run("osascript", ["-e", $"tell application \"System Events\" to tell current desktop to set picture to POSIX file \"{escaped}\""]);
        if (code != 0) throw new PhotoLibraryException($"macOS could not set the desktop wallpaper: {err.Trim()}");
    }

    static void SetWallpaperLinux(string source)
    {
        var uri = new Uri(source).AbsoluteUri;
        (int, string) SetKey(string key) => Run("gsettings", ["set", "org.gnome.desktop.background", key, uri]);
        (int code, string _) result;
        try { result = SetKey("picture-uri"); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to start GNOME wallpaper service: {e.Message}"); }
        if (result.code != 0) throw new PhotoLibraryException("This Linux desktop environment does not support setting wallpapers from Lap");
        // GNOME 42+ keeps a separate dark wallpaper; older schemas reject this key.
        try { SetKey("picture-uri-dark"); } catch { }
    }
}
