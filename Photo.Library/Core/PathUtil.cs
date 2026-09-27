namespace Photo.Library.Core;

/// <summary>Component-wise path helpers equivalent to Rust's std::path semantics.</summary>
public static class PathUtil
{
    public static readonly char Sep = Path.DirectorySeparatorChar;
    public static readonly string SepStr = Path.DirectorySeparatorChar.ToString();

    static bool IsSep(char c) => c == '/' || (OperatingSystem.IsWindows() && c == '\\');

    /// <summary>Split into normal components, dropping empty and "." parts; keeps the root prefix as the first entry.</summary>
    public static List<string> Components(string path)
    {
        var parts = new List<string>();
        if (string.IsNullOrEmpty(path)) return parts;
        var root = Path.GetPathRoot(path) ?? "";
        if (root.Length > 0) parts.Add(root.TrimEnd('/', '\\') + Sep);
        int i = root.Length;
        int start = i;
        for (; i <= path.Length; i++)
        {
            if (i == path.Length || IsSep(path[i]))
            {
                if (i > start)
                {
                    var part = path[start..i];
                    if (part != ".") parts.Add(part);
                }
                start = i + 1;
            }
        }
        return parts;
    }

    /// <summary>Rust Path::starts_with: whole-component prefix match.</summary>
    public static bool StartsWith(string path, string prefix)
    {
        var a = Components(path);
        var b = Components(prefix);
        if (b.Count > a.Count) return false;
        for (int i = 0; i < b.Count; i++)
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
        return true;
    }

    /// <summary>Rust Path::strip_prefix: remaining components, or null when not a prefix.</summary>
    public static List<string>? StripPrefix(string path, string prefix)
    {
        var a = Components(path);
        var b = Components(prefix);
        if (b.Count > a.Count) return null;
        for (int i = 0; i < b.Count; i++)
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return null;
        return a.GetRange(b.Count, a.Count - b.Count);
    }

    public static bool PathEquals(string a, string b)
    {
        var x = Components(a);
        var y = Components(b);
        return x.Count == y.Count && x.Zip(y).All(p => string.Equals(p.First, p.Second, StringComparison.Ordinal));
    }

    /// <summary>Rust Path::parent (string form), or null for a root/empty path.</summary>
    public static string? Parent(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        if (trimmed.Length == 0) return null;
        var root = Path.GetPathRoot(path) ?? "";
        if (trimmed.Length + 1 <= root.Length || path == root) return null;
        var dir = Path.GetDirectoryName(trimmed);
        return dir;
    }

    /// <summary>File name of the final component (Rust Path::file_name).</summary>
    public static string FileName(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        return Path.GetFileName(trimmed);
    }
}
