using System.Globalization;
using System.Text;

namespace Photo.Library.Services;

public sealed record GeoRecord(double Lat, double Lon, string Name, string Admin1, string Admin2, string Cc);

/// <summary>
/// Offline reverse geocoder over the bundled GeoNames cities.csv: nearest city on the unit
/// sphere (the original used an R-tree over the same 3D points).
/// </summary>
public sealed class Geocoder
{
    static readonly Lazy<Geocoder> Shared = new(() =>
    {
        Log.Info("Initializing ReverseGeocoder...");
        return new Geocoder(Path.Combine(AppContext.BaseDirectory, "data", "cities.csv"));
    });

    public static Geocoder Instance => Shared.Value;

    readonly GeoRecord[] _records = [];
    readonly double[] _xyz = [];   // 3 doubles per point
    readonly int[] _tree = [];     // implicit KD-tree: permutation of record indices

    public Geocoder(string csvPath)
    {
        if (!File.Exists(csvPath))
        {
            Log.Error($"Geocoder data not found: {csvPath}");
            return;
        }
        var records = new List<GeoRecord>(150_000);
        using (var reader = new StreamReader(csvPath, Encoding.UTF8))
        {
            reader.ReadLine(); // header
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                var f = ParseCsvLine(line);
                if (f.Count < 6) continue;
                if (!double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
                    || !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
                    continue;
                records.Add(new GeoRecord(lat, lon, f[2], f[3], f[4], f[5]));
            }
        }
        _records = records.ToArray();
        _xyz = new double[_records.Length * 3];
        for (int i = 0; i < _records.Length; i++)
        {
            var (x, y, z) = ToXyz(_records[i].Lat, _records[i].Lon);
            _xyz[i * 3] = x;
            _xyz[i * 3 + 1] = y;
            _xyz[i * 3 + 2] = z;
        }
        _tree = Enumerable.Range(0, _records.Length).ToArray();
        Build(0, _tree.Length, 0);
    }

    static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = false;
                }
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        fields.Add(sb.ToString());
        return fields;
    }

    static (double, double, double) ToXyz(double lat, double lon)
    {
        double la = lat * Math.PI / 180, lo = lon * Math.PI / 180;
        return (Math.Cos(la) * Math.Cos(lo), Math.Cos(la) * Math.Sin(lo), Math.Sin(la));
    }

    /// <summary>Build a balanced KD-tree in place: median at mid, left/right halves recursively.</summary>
    void Build(int lo, int hi, int depth)
    {
        if (hi - lo <= 1) return;
        int axis = depth % 3;
        int mid = (lo + hi) / 2;
        var span = _tree.AsSpan(lo, hi - lo);
        span.Sort((a, b) => _xyz[a * 3 + axis].CompareTo(_xyz[b * 3 + axis]));
        Build(lo, mid, depth + 1);
        Build(mid + 1, hi, depth + 1);
    }

    public GeoRecord? Search(GeoPoint position)
    {
        if (_records.Length == 0) return null;
        var (qx, qy, qz) = ToXyz(position.Latitude, position.Longitude);
        double[] q = [qx, qy, qz];
        int best = -1;
        double bestDist = double.MaxValue;
        Nearest(0, _tree.Length, 0, q, ref best, ref bestDist);
        return best < 0 ? null : _records[best];
    }

    void Nearest(int lo, int hi, int depth, double[] q, ref int best, ref double bestDist)
    {
        if (hi <= lo) return;
        int mid = (lo + hi) / 2;
        int idx = _tree[mid];
        double dx = _xyz[idx * 3] - q[0], dy = _xyz[idx * 3 + 1] - q[1], dz = _xyz[idx * 3 + 2] - q[2];
        double d = dx * dx + dy * dy + dz * dz;
        if (d < bestDist) { bestDist = d; best = idx; }
        int axis = depth % 3;
        double diff = q[axis] - _xyz[idx * 3 + axis];
        if (diff < 0)
        {
            Nearest(lo, mid, depth + 1, q, ref best, ref bestDist);
            if (diff * diff < bestDist) Nearest(mid + 1, hi, depth + 1, q, ref best, ref bestDist);
        }
        else
        {
            Nearest(mid + 1, hi, depth + 1, q, ref best, ref bestDist);
            if (diff * diff < bestDist) Nearest(lo, mid, depth + 1, q, ref best, ref bestDist);
        }
    }
}
