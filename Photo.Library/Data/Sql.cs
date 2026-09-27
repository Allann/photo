using System.Collections.Concurrent;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Photo.Library.Data;

/// <summary>
/// Thin rusqlite-style helpers over Microsoft.Data.Sqlite. Parameters are bound
/// positionally: bare <c>?</c> placeholders are numbered, and argument i binds
/// to <c>?{i+1}</c>, matching the <c>params![]</c> convention of the original code.
/// </summary>
public static class Sql
{
    static readonly ConcurrentDictionary<string, (string Sql, int MaxIndex)> Normalized = new();

    /// <summary>Number bare '?' placeholders outside of string literals and identifiers.</summary>
    static (string Sql, int MaxIndex) Normalize(string sql) => Normalized.GetOrAdd(sql, static s =>
    {
        var sb = new StringBuilder(s.Length + 16);
        int next = 0, max = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c is '\'' or '"' or '`')
            {
                int end = s.IndexOf(c, i + 1);
                while (end >= 0 && end + 1 < s.Length && s[end + 1] == c) end = s.IndexOf(c, end + 2);
                if (end < 0) end = s.Length - 1;
                sb.Append(s, i, end - i + 1);
                i = end;
                continue;
            }
            if (c == '-' && i + 1 < s.Length && s[i + 1] == '-')
            {
                int end = s.IndexOf('\n', i);
                if (end < 0) end = s.Length - 1;
                sb.Append(s, i, end - i + 1);
                i = end;
                continue;
            }
            if (c == '?')
            {
                int j = i + 1;
                while (j < s.Length && char.IsAsciiDigit(s[j])) j++;
                if (j > i + 1)
                {
                    int n = int.Parse(s.AsSpan(i + 1, j - i - 1));
                    max = Math.Max(max, n);
                    next = Math.Max(next, n);
                    sb.Append(s, i, j - i);
                    i = j - 1;
                }
                else
                {
                    next++;
                    max = Math.Max(max, next);
                    sb.Append('?').Append(next);
                }
                continue;
            }
            sb.Append(c);
        }
        return (sb.ToString(), max);
    });

    public static SqliteCommand Command(this SqliteConnection conn, string sql, IReadOnlyList<object?> args)
    {
        var (text, max) = Normalize(sql);
        var cmd = conn.CreateCommand();
        cmd.CommandText = text;
        int count = Math.Min(max, args.Count);
        for (int i = 0; i < count; i++)
            cmd.Parameters.AddWithValue("?" + (i + 1), ToDb(args[i]));
        // Parameters referenced but not supplied bind NULL, like an unbound SQLite parameter.
        for (int i = count; i < max; i++)
            cmd.Parameters.AddWithValue("?" + (i + 1), DBNull.Value);
        return cmd;
    }

    /// <summary>
    /// Domain values bind in their storage form: ids as the row id, points in time as Unix
    /// seconds, scan stamps as Unix milliseconds, durations as whole seconds.
    /// </summary>
    static object ToDb(object? value) => value switch
    {
        null => DBNull.Value,
        bool b => b ? 1L : 0L,
        uint u => (long)u,
        ulong ul => (long)ul,
        int i => (long)i,
        float f => (double)f,
        IEntityId id => id.Value,
        DateTimeOffset t => t.ToUnixTimeSeconds(),
        ScanStamp s => s.UnixMilliseconds,
        TimeSpan d => (long)d.TotalSeconds,
        _ => value,
    };

    public static int Exec(this SqliteConnection conn, string sql, params object?[] args)
    {
        using var cmd = conn.Command(sql, args);
        return cmd.ExecuteNonQuery();
    }

    /// <summary>Run several statements without parameters (rusqlite execute_batch).</summary>
    public static void ExecBatch(this SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public static List<T> Query<T>(this SqliteConnection conn, string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var cmd = conn.Command(sql, args);
        using var reader = cmd.ExecuteReader();
        var list = new List<T>();
        while (reader.Read()) list.Add(map(reader));
        return list;
    }

    /// <summary>Iterate rows lazily; the reader stays open while enumerating.</summary>
    public static IEnumerable<T> Stream<T>(this SqliteConnection conn, string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var cmd = conn.Command(sql, args);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) yield return map(reader);
    }

    public static T? QueryRowOpt<T>(this SqliteConnection conn, string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var cmd = conn.Command(sql, args);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? map(reader) : default;
    }

    public static bool TryQueryRow<T>(this SqliteConnection conn, string sql, Func<SqliteDataReader, T> map, out T value, params object?[] args)
    {
        using var cmd = conn.Command(sql, args);
        using var reader = cmd.ExecuteReader();
        if (reader.Read()) { value = map(reader); return true; }
        value = default!;
        return false;
    }

    public static T QueryRow<T>(this SqliteConnection conn, string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var cmd = conn.Command(sql, args);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) throw new Core.PhotoLibraryException("Query returned no rows");
        return map(reader);
    }

    public static long QueryLong(this SqliteConnection conn, string sql, params object?[] args) =>
        conn.QueryRow(sql, r => r.L(0), args);

    public static long? QueryLongOpt(this SqliteConnection conn, string sql, params object?[] args)
    {
        using var cmd = conn.Command(sql, args);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? reader.LN(0) : null;
    }

    public static long LastInsertRowId(this SqliteConnection conn) =>
        conn.QueryLong("SELECT last_insert_rowid()");

    public static SqlTransaction Tx(this SqliteConnection conn, bool immediate = false) => new(conn, immediate);

    // --- Row accessors (rusqlite row.get::<T>) ---------------------------------------------

    public static long L(this SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? throw new InvalidCastException($"Invalid column type Null at index: {i}") : r.GetInt64(i);
    public static long? LN(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);
    public static int I(this SqliteDataReader r, int i) => (int)r.L(i);
    public static int? IN(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : (int)r.GetInt64(i);
    public static double D(this SqliteDataReader r, int i) => r.GetDouble(i);
    public static double? DN(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
    public static float F(this SqliteDataReader r, int i) => (float)r.GetDouble(i);
    public static string S(this SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? throw new InvalidCastException($"Invalid column type Null at index: {i}") : r.GetString(i);
    public static string? SN(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    public static bool B(this SqliteDataReader r, int i) => r.GetInt64(i) != 0;
    public static bool? BN(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i) != 0;
    public static byte[]? Blob(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : (byte[])r.GetValue(i);

    public static TId Id<TId>(this SqliteDataReader r, int i) where TId : struct, IEntityId<TId> => TId.From(r.L(i));
    /// <summary>A nullable id column; 0 is treated as "none", as legacy rows used it that way.</summary>
    public static TId? IdN<TId>(this SqliteDataReader r, int i) where TId : struct, IEntityId<TId> =>
        r.LN(i) is { } v and > 0 ? TId.From(v) : null;
    /// <summary>A Unix-seconds column; NULL, 0 and out-of-range values read as unknown.</summary>
    public static DateTimeOffset? TimeN(this SqliteDataReader r, int i) => Photo.Library.Core.Time.FromUnixSeconds(r.LN(i));
    public static DateTimeOffset Time(this SqliteDataReader r, int i) => DateTimeOffset.FromUnixTimeSeconds(r.L(i));
    public static ScanStamp? ScanN(this SqliteDataReader r, int i) => ScanStamp.FromStored(r.LN(i));
    /// <summary>A whole-seconds duration column.</summary>
    public static TimeSpan? DurationN(this SqliteDataReader r, int i) => r.LN(i) is { } s ? TimeSpan.FromSeconds(s) : null;

    public static string Placeholders(int count) => string.Join(",", Enumerable.Repeat("?", count));
}

/// <summary>
/// A deferred (or immediate) SQL-level transaction. Using BEGIN/COMMIT directly keeps
/// ordinary commands usable inside the transaction without threading a transaction
/// object through every call, like rusqlite's <c>unchecked_transaction</c>.
/// Rolls back on dispose unless committed.
/// </summary>
public sealed class SqlTransaction : IDisposable
{
    readonly SqliteConnection _conn;
    bool _done;

    public SqlTransaction(SqliteConnection conn, bool immediate)
    {
        _conn = conn;
        conn.ExecBatch(immediate ? "BEGIN IMMEDIATE" : "BEGIN");
    }

    public void Commit()
    {
        if (_done) return;
        _conn.ExecBatch("COMMIT");
        _done = true;
    }

    public void Dispose()
    {
        if (_done) return;
        _done = true;
        try { _conn.ExecBatch("ROLLBACK"); } catch { /* connection already rolled back */ }
    }
}
