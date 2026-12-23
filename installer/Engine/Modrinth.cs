using System.Runtime.InteropServices;

namespace MCoop;

// Windows ships SQLite. Issue only a fixed profile query on a read-only handle.
internal static class Modrinth
{
    private const string Library = "winsqlite3.dll";

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr statement, IntPtr tail);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr statement);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr db);

    public static IEnumerable<Profile> Read(string root)
    {
        const int readOnly = 1, row = 100, done = 101;
        string[] queries =
        [
            "SELECT i.path,i.name,c.game_version,c.loader,c.loader_version,i.id FROM instances i " +
            "JOIN instance_content_sets c ON i.applied_content_set_id=c.id LIMIT 2000",
            "SELECT path,name,game_version,mod_loader,mod_loader_version,NULL FROM profiles LIMIT 2000"
        ];
        int rc = sqlite3_open_v2(Path.Combine(root, "app.db"), out var db, readOnly, IntPtr.Zero);
        try
        {
            if (rc != 0) throw new IOException("Cannot open the Modrinth profile index.");
            foreach (var sql in queries)
            {
                if (sqlite3_prepare_v2(db, sql, -1, out var stmt, IntPtr.Zero) != 0) continue;
                try
                {
                    string Col(int i) => Marshal.PtrToStringUTF8(sqlite3_column_text(stmt, i)) ?? "";
                    while ((rc = sqlite3_step(stmt)) == row)
                    {
                        var path = Col(0);
                        if (path is "" or "." or ".." || path.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                        var folder = Path.Combine(root, "profiles", path);
                        if (!Directory.Exists(folder)) continue;
                        yield return new Profile("Modrinth", Col(1), folder, Col(2), Profile.LoaderName(Col(3)),
                            Profile.NormalizeVersion(Col(4), Col(2)), Col(5));
                    }
                    if (rc != done) throw new IOException("Modrinth is busy. Close the launcher and scan again.");
                    yield break;
                }
                finally { sqlite3_finalize(stmt); }
            }
            throw new IOException("Unrecognized Modrinth profile index.");
        }
        finally { if (db != IntPtr.Zero) sqlite3_close(db); }
    }
}
