using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace VocabHuggingMe.Services;

// Windows' built-in SQLite. All calls run on the UI thread, one connection per app.
public sealed class LocalStore : IDisposable
{
    private const string Lib = "winsqlite3.dll";
    [DllImport(Lib, ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int sqlite3_open16(string path, out nint db);
    [DllImport(Lib, ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(nint db, string sql, int size, out nint stmt, nint tail);
    [DllImport(Lib, ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(nint stmt, int i, string value, int size, nint destructor);
    [DllImport(Lib)] static extern int sqlite3_step(nint stmt);
    [DllImport(Lib)] static extern nint sqlite3_column_text16(nint stmt, int i);
    [DllImport(Lib)] static extern int sqlite3_finalize(nint stmt);
    [DllImport(Lib)] static extern nint sqlite3_errmsg16(nint db);
    [DllImport(Lib)] static extern int sqlite3_close(nint db);
    private nint db;
    public LocalStore(string dir)
    {
        Directory.CreateDirectory(dir);
        Check(sqlite3_open16(Path.Combine(dir, "learning.sqlite3"), out db));
        Query("PRAGMA busy_timeout=2500");
        Query("PRAGMA journal_mode=WAL");
        Query("CREATE TABLE IF NOT EXISTS records(kind TEXT,k TEXT,data TEXT,PRIMARY KEY(kind,k))");
    }
    void Check(int rc)
    {
        if (rc != 0) throw new IOException("本地记录写入或读取失败 " + Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
    }
    Dictionary<string, string> Query(string sql, params string[] args)
    {
        Dictionary<string, string> rows = [];
        Check(sqlite3_prepare16_v2(db, sql, -1, out var stmt, 0));
        try
        {
            for (int i = 0; i < args.Length; i++) Check(sqlite3_bind_text16(stmt, i + 1, args[i], -1, -1));
            int rc;
            while ((rc = sqlite3_step(stmt)) == 100)
                if (sql.StartsWith("SELECT")) rows[Marshal.PtrToStringUni(sqlite3_column_text16(stmt, 0))!] = Marshal.PtrToStringUni(sqlite3_column_text16(stmt, 1))!;
            if (rc != 101) Check(rc);
            return rows;
        }
        finally { sqlite3_finalize(stmt); }
    }
    public Dictionary<string, T> All<T>(string kind) => Query("SELECT k,data FROM records WHERE kind=?", kind)
        .ToDictionary(x => x.Key, x => JsonSerializer.Deserialize<T>(x.Value)!);
    public void Put<T>(string kind, string key, T value) => Query("INSERT OR REPLACE INTO records VALUES(?,?,?)", kind, key, JsonSerializer.Serialize(value));
    public void Clear(string kind) => Query("DELETE FROM records WHERE kind=?", kind);
    public void Remove(string kind, string key) => Query("DELETE FROM records WHERE kind=? AND k=?", kind, key);
    public void Atomic(Action action)
    {
        Query("BEGIN IMMEDIATE");
        try { action(); Query("COMMIT"); }
        catch { Query("ROLLBACK"); throw; }
    }
    public void Dispose() { if (db != 0) sqlite3_close(db); db = 0; }
}
