using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ImageMagick;

namespace Photo.Library.Host;

/// <summary>System clipboard: file lists and images. Win32 on Windows, osascript on macOS, wl-clipboard/xclip on Linux.</summary>
public static partial class Clipboard
{
    /// <summary>Put files (and optionally a PNG preview) on the clipboard.</summary>
    public static void CopyFilesAndImage(List<string> files, byte[]? png)
    {
        if (OperatingSystem.IsWindows()) Win.CopyFilesAndImage(files, png);
        else if (OperatingSystem.IsMacOS()) Mac.CopyFiles(files);
        else Linux.CopyFiles(files);
    }

    public static bool SetImagePng(byte[] png)
    {
        if (OperatingSystem.IsWindows()) return Win.SetImagePng(png);
        if (OperatingSystem.IsMacOS()) return Mac.SetImagePng(png);
        return Linux.SetImagePng(png);
    }

    public static List<string> GetFilePaths()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return Win.GetFilePaths();
            if (OperatingSystem.IsMacOS()) return Mac.GetFilePaths();
            return Linux.GetFilePaths();
        }
        catch { return []; }
    }

    public static byte[]? GetImagePng()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return Win.GetImagePng();
            if (OperatingSystem.IsMacOS()) return Mac.GetImagePng();
            return Linux.GetImagePng();
        }
        catch { return null; }
    }

    public static string? GetText()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return Win.GetText();
            var bytes = OperatingSystem.IsMacOS()
                ? Run("pbpaste", [], null)
                : Run("wl-paste", ["--no-newline"], null) ?? Run("xclip", ["-selection", "clipboard", "-o"], null);
            return bytes is null ? null : Encoding.UTF8.GetString(bytes);
        }
        catch { return null; }
    }

    static byte[]? Run(string file, string[] args, byte[]? input)
    {
        try
        {
            var psi = new ProcessStartInfo(file)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = input is not null,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return null;
            if (input is not null)
            {
                p.StandardInput.BaseStream.Write(input);
                p.StandardInput.Close();
            }
            using var ms = new MemoryStream();
            var copy = p.StandardOutput.BaseStream.CopyToAsync(ms);
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(10_000))
            {
                try { p.Kill(true); } catch { }
                return null;
            }
            copy.Wait(2000);
            return p.ExitCode == 0 ? ms.ToArray() : null;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------------------------
    // Windows
    // ------------------------------------------------------------------------------------

    static partial class Win
    {
        const uint CfUnicodeText = 13, CfHdrop = 15, CfDib = 8, CfDibV5 = 17;
        const uint GmemMoveable = 0x0002;

        [LibraryImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool OpenClipboard(IntPtr owner);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CloseClipboard();

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool EmptyClipboard();

        [LibraryImport("user32.dll")]
        private static partial IntPtr SetClipboardData(uint format, IntPtr mem);

        [LibraryImport("user32.dll")]
        private static partial IntPtr GetClipboardData(uint format);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool IsClipboardFormatAvailable(uint format);

        [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial uint RegisterClipboardFormat(string name);

        [LibraryImport("kernel32.dll")]
        private static partial IntPtr GlobalAlloc(uint flags, nuint bytes);

        [LibraryImport("kernel32.dll")]
        private static partial IntPtr GlobalLock(IntPtr mem);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GlobalUnlock(IntPtr mem);

        [LibraryImport("kernel32.dll")]
        private static partial nuint GlobalSize(IntPtr mem);

        [LibraryImport("kernel32.dll")]
        private static partial IntPtr GlobalFree(IntPtr mem);

        [DllImport("shell32.dll", EntryPoint = "DragQueryFileW", CharSet = CharSet.Unicode)]
        static extern uint DragQueryFile(IntPtr drop, uint index, [Out] char[]? file, uint size);

        static void Open()
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                if (OpenClipboard(IntPtr.Zero)) return;
                Thread.Sleep(30);
            }
            throw new PhotoLibraryException("Failed to open clipboard");
        }

        static IntPtr Alloc(ReadOnlySpan<byte> data)
        {
            var mem = GlobalAlloc(GmemMoveable, (nuint)data.Length);
            if (mem == IntPtr.Zero) throw new PhotoLibraryException("Failed to allocate clipboard memory");
            var ptr = GlobalLock(mem);
            unsafe { data.CopyTo(new Span<byte>((void*)ptr, data.Length)); }
            GlobalUnlock(mem);
            return mem;
        }

        static void Set(uint format, ReadOnlySpan<byte> data)
        {
            var mem = Alloc(data);
            if (SetClipboardData(format, mem) == IntPtr.Zero)
            {
                GlobalFree(mem);
                throw new PhotoLibraryException("Failed to set clipboard data");
            }
        }

        static byte[]? Get(uint format)
        {
            if (!IsClipboardFormatAvailable(format)) return null;
            var mem = GetClipboardData(format);
            if (mem == IntPtr.Zero) return null;
            var ptr = GlobalLock(mem);
            if (ptr == IntPtr.Zero) return null;
            try
            {
                var size = (int)GlobalSize(mem);
                var result = new byte[size];
                Marshal.Copy(ptr, result, 0, size);
                return result;
            }
            finally { GlobalUnlock(mem); }
        }

        static byte[] DropFiles(List<string> files)
        {
            // DROPFILES header (20 bytes) followed by a double-NUL terminated UTF-16 list.
            var list = Encoding.Unicode.GetBytes(string.Join('\0', files) + "\0\0");
            var data = new byte[20 + list.Length];
            BitConverter.GetBytes(20).CopyTo(data, 0); // pFiles
            BitConverter.GetBytes(1).CopyTo(data, 16); // fWide
            list.CopyTo(data, 20);
            return data;
        }

        static byte[] PngToDib(byte[] png)
        {
            using var img = new MagickImage(png);
            var bmp = img.ToByteArray(MagickFormat.Bmp3);
            return bmp[14..]; // strip BITMAPFILEHEADER
        }

        public static void CopyFilesAndImage(List<string> files, byte[]? png)
        {
            Open();
            try
            {
                if (!EmptyClipboard()) throw new PhotoLibraryException("Failed to clear clipboard");
                Set(CfHdrop, DropFiles(files));
                if (png is not null)
                {
                    var pngFormat = RegisterClipboardFormat("PNG");
                    if (pngFormat == 0) throw new PhotoLibraryException("Failed to register PNG clipboard format");
                    Set(pngFormat, png);
                }
            }
            finally { CloseClipboard(); }
        }

        public static bool SetImagePng(byte[] png)
        {
            var dib = PngToDib(png);
            Open();
            try
            {
                EmptyClipboard();
                Set(CfDib, dib);
                var pngFormat = RegisterClipboardFormat("PNG");
                if (pngFormat != 0) Set(pngFormat, png);
                return true;
            }
            finally { CloseClipboard(); }
        }

        public static List<string> GetFilePaths()
        {
            Open();
            try
            {
                if (!IsClipboardFormatAvailable(CfHdrop)) return [];
                var drop = GetClipboardData(CfHdrop);
                if (drop == IntPtr.Zero) return [];
                uint count = DragQueryFile(drop, 0xFFFFFFFF, null, 0);
                var result = new List<string>();
                for (uint i = 0; i < count; i++)
                {
                    uint len = DragQueryFile(drop, i, null, 0);
                    var buffer = new char[len + 1];
                    DragQueryFile(drop, i, buffer, len + 1);
                    result.Add(new string(buffer, 0, (int)len));
                }
                return result;
            }
            finally { CloseClipboard(); }
        }

        public static byte[]? GetImagePng()
        {
            byte[]? png = null, dib = null;
            Open();
            try
            {
                var pngFormat = RegisterClipboardFormat("PNG");
                if (pngFormat != 0) png = Get(pngFormat);
                if (png is null) dib = Get(CfDibV5) ?? Get(CfDib);
            }
            finally { CloseClipboard(); }
            if (png is not null) return png;
            if (dib is null || dib.Length < 40) return null;

            // Rebuild a BMP file around the DIB and convert it to PNG.
            int headerSize = BitConverter.ToInt32(dib, 0);
            int bitCount = BitConverter.ToInt16(dib, 14);
            int compression = BitConverter.ToInt32(dib, 16);
            int colorsUsed = BitConverter.ToInt32(dib, 32);
            int masks = compression == 3 && headerSize == 40 ? 12 : 0;
            int palette = bitCount <= 8 ? (colorsUsed == 0 ? 1 << bitCount : colorsUsed) * 4 : colorsUsed * 4;
            int offset = 14 + headerSize + masks + palette;
            var bmp = new byte[14 + dib.Length];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
            BitConverter.GetBytes(offset).CopyTo(bmp, 10);
            dib.CopyTo(bmp, 14);
            using var img = new MagickImage(bmp, MagickFormat.Bmp);
            // 32-bit DIBs from most apps carry an undefined alpha channel.
            if (bitCount == 32 && headerSize == 40) img.Alpha(AlphaOption.Off);
            return img.ToByteArray(MagickFormat.Png);
        }

        public static string? GetText()
        {
            Open();
            try
            {
                var data = Get(CfUnicodeText);
                if (data is null) return null;
                var text = Encoding.Unicode.GetString(data);
                int nul = text.IndexOf('\0');
                return nul >= 0 ? text[..nul] : text;
            }
            finally { CloseClipboard(); }
        }
    }

    // ------------------------------------------------------------------------------------
    // macOS
    // ------------------------------------------------------------------------------------

    static class Mac
    {
        static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        public static void CopyFiles(List<string> files)
        {
            var list = string.Join(", ", files.Select(f => $"(POSIX file {Quote(f)})"));
            if (Run("osascript", ["-e", $"set the clipboard to {{{list}}}"], null) is null)
                throw new PhotoLibraryException("Failed to write file and image to clipboard");
        }

        public static bool SetImagePng(byte[] png)
        {
            var temp = Path.Combine(Path.GetTempPath(), $"lap_clip_{Guid.NewGuid():N}.png");
            try
            {
                File.WriteAllBytes(temp, png);
                return Run("osascript", ["-e", $"set the clipboard to (read (POSIX file {Quote(temp)}) as «class PNGf»)"], null) is not null;
            }
            finally { try { File.Delete(temp); } catch { } }
        }

        public static List<string> GetFilePaths()
        {
            const string script = """
                set out to ""
                try
                  set theItems to the clipboard as «class furl»
                  set out to POSIX path of theItems
                end try
                return out
                """;
            var bytes = Run("osascript", ["-e", script], null);
            var text = bytes is null ? "" : Encoding.UTF8.GetString(bytes).Trim();
            return text.Length == 0 ? [] : [text];
        }

        public static byte[]? GetImagePng()
        {
            var temp = Path.Combine(Path.GetTempPath(), $"lap_clip_{Guid.NewGuid():N}.png");
            var script = $"""
                set f to POSIX file {Quote(temp)}
                set d to the clipboard as «class PNGf»
                set h to open for access f with write permission
                write d to h
                close access h
                """;
            try
            {
                if (Run("osascript", ["-e", script], null) is null || !File.Exists(temp)) return null;
                return File.ReadAllBytes(temp);
            }
            finally { try { File.Delete(temp); } catch { } }
        }
    }

    // ------------------------------------------------------------------------------------
    // Linux
    // ------------------------------------------------------------------------------------

    static class Linux
    {
        static bool Wayland => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));

        static bool Copy(string mime, byte[] data)
        {
            // wl-copy/xclip keep serving the selection after we return.
            return Wayland
                ? Spawn("wl-copy", ["--type", mime], data)
                : Spawn("xclip", ["-selection", "clipboard", "-t", mime, "-i"], data);
        }

        static bool Spawn(string file, string[] args, byte[] input)
        {
            try
            {
                var psi = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in args) psi.ArgumentList.Add(a);
                var p = Process.Start(psi);
                if (p is null) return false;
                p.StandardInput.BaseStream.Write(input);
                p.StandardInput.Close();
                return true;
            }
            catch { return false; }
        }

        static byte[]? Paste(string mime) => Wayland
            ? Run("wl-paste", ["--no-newline", "--type", mime], null)
            : Run("xclip", ["-selection", "clipboard", "-t", mime, "-o"], null);

        public static void CopyFiles(List<string> files)
        {
            var uris = string.Join("\r\n", files.Select(f => new Uri(f).AbsoluteUri));
            if (!Copy("text/uri-list", Encoding.UTF8.GetBytes(uris)))
                throw new PhotoLibraryException("Failed to write file and image to clipboard (install wl-clipboard or xclip)");
        }

        public static bool SetImagePng(byte[] png) => Copy("image/png", png);

        public static List<string> GetFilePaths()
        {
            var data = Paste("text/uri-list");
            if (data is null) return [];
            return Encoding.UTF8.GetString(data)
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Where(l => l.StartsWith("file://"))
                .Select(l => Uri.UnescapeDataString(new Uri(l).LocalPath))
                .ToList();
        }

        public static byte[]? GetImagePng() => Paste("image/png");
    }
}
