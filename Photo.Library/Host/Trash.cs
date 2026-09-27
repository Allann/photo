using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Photo.Library.Host;

/// <summary>Move files and folders to the OS recycle bin / Trash.</summary>
public static partial class Trash
{
    public static void MoveToTrash(string path)
    {
        if (OperatingSystem.IsWindows()) Windows(path);
        else if (OperatingSystem.IsMacOS()) Mac(path);
        else Linux(path);
    }

    // ------------------------------------------------------------------------------------
    // Windows: SHFileOperation with FOF_ALLOWUNDO
    // ------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        public IntPtr pFrom;
        public IntPtr pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public IntPtr lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperationW(ref ShFileOpStruct op);

    const uint FoDelete = 3;
    const ushort FofSilent = 0x0004, FofNoConfirmation = 0x0010, FofAllowUndo = 0x0040, FofNoErrorUi = 0x0400, FofWantNukeWarning = 0x4000;

    static void Windows(string path)
    {
        var full = Path.GetFullPath(path).Replace('/', '\\');
        var from = Marshal.StringToHGlobalUni(full + "\0\0");
        try
        {
            var op = new ShFileOpStruct
            {
                wFunc = FoDelete,
                pFrom = from,
                fFlags = (ushort)(FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi | FofWantNukeWarning),
            };
            int result = SHFileOperationW(ref op);
            if (result != 0) throw new PhotoLibraryException($"Failed to move to Recycle Bin (error 0x{result:X}): {path}");
            if (op.fAnyOperationsAborted != 0) throw new PhotoLibraryException($"Moving to Recycle Bin was cancelled: {path}");
        }
        finally { Marshal.FreeHGlobal(from); }
    }

    // ------------------------------------------------------------------------------------
    // macOS: -[NSFileManager trashItemAtURL:resultingItemURL:error:] via the Objective-C runtime
    // ------------------------------------------------------------------------------------

    const string ObjC = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr MsgSend(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr MsgSend(IntPtr receiver, IntPtr selector, IntPtr arg);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr MsgSendStr(IntPtr receiver, IntPtr selector, string arg);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool MsgSendBool(IntPtr receiver, IntPtr selector, IntPtr arg1, IntPtr arg2, out IntPtr error);

    static void Mac(string path)
    {
        var pool = MsgSend(MsgSend(objc_getClass("NSAutoreleasePool"), sel_registerName("alloc")), sel_registerName("init"));
        try
        {
            var nsPath = MsgSendStr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), Path.GetFullPath(path));
            var url = MsgSend(objc_getClass("NSURL"), sel_registerName("fileURLWithPath:"), nsPath);
            var manager = MsgSend(objc_getClass("NSFileManager"), sel_registerName("defaultManager"));
            if (!MsgSendBool(manager, sel_registerName("trashItemAtURL:resultingItemURL:error:"), url, IntPtr.Zero, out var error))
            {
                var description = "unknown error";
                if (error != IntPtr.Zero)
                {
                    var ns = MsgSend(error, sel_registerName("localizedDescription"));
                    var utf8 = MsgSend(ns, sel_registerName("UTF8String"));
                    description = Marshal.PtrToStringUTF8(utf8) ?? description;
                }
                throw new PhotoLibraryException($"Failed to move to Trash: {description}");
            }
        }
        finally
        {
            MsgSend(pool, sel_registerName("drain"));
        }
    }

    // ------------------------------------------------------------------------------------
    // Linux: gio trash, falling back to the freedesktop.org home trash
    // ------------------------------------------------------------------------------------

    static void Linux(string path)
    {
        try
        {
            var psi = new ProcessStartInfo("gio") { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            psi.ArgumentList.Add("trash");
            psi.ArgumentList.Add(path);
            using var p = Process.Start(psi);
            if (p is not null)
            {
                p.WaitForExit(30_000);
                if (p.HasExited && p.ExitCode == 0) return;
            }
        }
        catch { }
        FreedesktopTrash(path);
    }

    static void FreedesktopTrash(string path)
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(dataHome))
            dataHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var trash = Path.Combine(dataHome, "Trash");
        var files = Path.Combine(trash, "files");
        var info = Path.Combine(trash, "info");
        Directory.CreateDirectory(files);
        Directory.CreateDirectory(info);

        var full = Path.GetFullPath(path);
        var name = Path.GetFileName(full.TrimEnd('/'));
        var candidate = name;
        for (int i = 2; File.Exists(Path.Combine(files, candidate)) || Directory.Exists(Path.Combine(files, candidate))
             || File.Exists(Path.Combine(info, candidate + ".trashinfo")); i++)
            candidate = $"{Path.GetFileNameWithoutExtension(name)}.{i}{Path.GetExtension(name)}";

        var escaped = string.Join("/", full.Split('/').Select(Uri.EscapeDataString));
        File.WriteAllText(Path.Combine(info, candidate + ".trashinfo"),
            $"[Trash Info]\nPath={escaped}\nDeletionDate={DateTime.Now:yyyy-MM-ddTHH:mm:ss}\n", new UTF8Encoding(false));
        try
        {
            if (Directory.Exists(full)) Directory.Move(full, Path.Combine(files, candidate));
            else File.Move(full, Path.Combine(files, candidate));
        }
        catch (Exception e)
        {
            try { File.Delete(Path.Combine(info, candidate + ".trashinfo")); } catch { }
            throw new PhotoLibraryException($"Failed to move to Trash: {e.Message}");
        }
    }
}
