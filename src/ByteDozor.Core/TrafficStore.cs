using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ByteDozor.Core;

public sealed record TrafficRow(DateOnly Day, string App, string Country, TrafficZone Zone,
    long Sent, long Received, int Hour = -1, string Exe = "")
{
    public long Total => Sent + Received;
}
public sealed record AppUsage(string App, long Russia, long Foreign, long Local, long Unknown,
    long Sent, long Received, string Exe = "")
{
    public long Total => Sent + Received;
}

public sealed partial class TrafficStore
{
    private readonly record struct Key(DateOnly Day, int Hour, string App, string Exe, string Country, TrafficZone Zone);
    private readonly record struct Counter(long Sent, long Received);
    private readonly object gate = new(), saveGate = new();
    private Dictionary<Key, Counter> pending = new();
    private readonly string connectionString;
    public string Path { get; }
    static TrafficStore() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    public TrafficStore(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        connectionString = new SqliteConnectionStringBuilder { DataSource = Path, DefaultTimeout = 5, Pooling = false }.ToString();
    }
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }
    public string QuickCheck()
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="PRAGMA quick_check(1)";
        return cmd.ExecuteScalar()?.ToString()??"Нет ответа";
    }
    public void Load(string? legacyPath = null)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS activity_minutes(day INTEGER,minute INTEGER,app TEXT,exe TEXT,sent INTEGER,received INTEGER,PRIMARY KEY(day,minute,app,exe)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS traffic(
                day INTEGER, hour INTEGER, app TEXT, exe TEXT, country TEXT, zone INTEGER,
                sent INTEGER NOT NULL, received INTEGER NOT NULL,
                PRIMARY KEY(day,hour,app,exe,country,zone)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS migrations(name TEXT PRIMARY KEY);
            """;
        cmd.ExecuteNonQuery();
        if (legacyPath == null || !File.Exists(legacyPath)) return;
        using var tx = db.BeginTransaction();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT OR IGNORE INTO migrations VALUES('json-v1')";
        if (cmd.ExecuteNonQuery() == 0) return;
        using var stream = File.OpenRead(legacyPath);
        var rows = JsonSerializer.Deserialize<TrafficRow[]>(stream) ??
            throw new InvalidDataException("Файл статистики пуст.");
        foreach (var r in rows)
            if (r is null || string.IsNullOrWhiteSpace(r.App) || string.IsNullOrWhiteSpace(r.Country) ||
                r.Sent < 0 || r.Received < 0 || !Enum.IsDefined(r.Zone) || r.Sent > long.MaxValue - r.Received)
                throw new InvalidDataException("Некорректная запись статистики.");
        Write(db, tx, rows.Select(r => r with { Hour = -1, Exe = "" }));
        tx.Commit();
    }

    public void Add(DateOnly day, string app, GeoResult geo, bool outgoing, long bytes, int hour = -1, string exe = "", int minute = -1)
    {
        if (bytes <= 0) return;
        var key = new Key(day, hour, app, exe, geo.Country, geo.Zone);
        lock (gate)
        {
            if(minute is >=0 and <60 && hour is >=0 and <24 && geo.Zone!=TrafficZone.Local)
                Accumulate(day,hour*60+minute,app,exe,outgoing,bytes);
            var prev = pending.GetValueOrDefault(key);
            pending[key] = outgoing ? prev with { Sent = checked(prev.Sent + bytes) }
                                    : prev with { Received = checked(prev.Received + bytes) };
        }
    }

    private static void Write(SqliteConnection db, SqliteTransaction tx, IEnumerable<TrafficRow> rows)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO traffic VALUES($day,$hour,$app,$exe,$country,$zone,$sent,$received)
            ON CONFLICT(day,hour,app,exe,country,zone) DO UPDATE SET
                sent=sent+excluded.sent, received=received+excluded.received
            """;
        foreach (var p in new[]{"$day","$hour","$app","$exe","$country","$zone","$sent","$received"})
            cmd.Parameters.Add(p, p is "$app" or "$exe" or "$country" ? SqliteType.Text : SqliteType.Integer);
        cmd.Prepare();
        foreach (var r in rows)
        {
            var a = cmd.Parameters;
            a[0].Value=r.Day.DayNumber; a[1].Value=r.Hour; a[2].Value=r.App; a[3].Value=r.Exe;
            a[4].Value=r.Country; a[5].Value=(int)r.Zone; a[6].Value=r.Sent; a[7].Value=r.Received;
            cmd.ExecuteNonQuery();
        }
    }

    public void Save()
    {
        lock (saveGate)
        {
            Dictionary<Key,Counter> batch;
            Dictionary<MinuteKey,Counter> minuteBatch;
            lock (gate)
            {
                if (pending.Count == 0) return;
                minuteBatch=minutes;minutes=[];
                batch = pending;
                pending = new();
            }
            try
            {
                using var db = Open();
                using var tx = db.BeginTransaction();
                WriteMinutes(db,tx,minuteBatch);
                Write(db, tx, batch.Select(p => new TrafficRow(p.Key.Day,p.Key.App,p.Key.Country,p.Key.Zone,
                    p.Value.Sent,p.Value.Received,p.Key.Hour,p.Key.Exe)));
                tx.Commit();
            }
            catch
            {
                lock(gate)foreach(var (key,entry) in minuteBatch)MergeMinute(key,entry);
                lock (gate)
                    foreach (var (k,v) in batch)
                    {
                        var c = pending.GetValueOrDefault(k);
                        pending[k] = new(c.Sent+v.Sent,c.Received+v.Received);
                    }
                throw;
            }
        }
    }
    public void Backup()
    {
        lock (saveGate)
        {
            using var db = Open();
            string temp = Path + ".backup.tmp";
            using (var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=temp, Pooling=false }.ToString()))
            {
                copy.Open();
                db.BackupDatabase(copy);
            }
            File.Move(temp,Path+".bak",true);
        }
    }

    public TrafficRow[] Snapshot(DateOnly? since=null, DateOnly? until=null, bool hourly=true)
    {
        Save();
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"""
            SELECT day, {(hourly ? "hour" : "-1")}, app, exe, country, zone, sum(sent), sum(received)
            FROM traffic WHERE day BETWEEN $a AND $b
            GROUP BY day, {(hourly ? "hour," : "")} app, exe, country, zone
            """;
        cmd.Parameters.AddWithValue("$a",since?.DayNumber ?? 0);
        cmd.Parameters.AddWithValue("$b",until?.DayNumber ?? DateOnly.MaxValue.DayNumber);
        var rows = new List<TrafficRow>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            rows.Add(new(DateOnly.FromDayNumber(reader.GetInt32(0)),reader.GetString(2),reader.GetString(4),
                (TrafficZone)reader.GetInt32(5),reader.GetInt64(6),reader.GetInt64(7),reader.GetInt32(1),reader.GetString(3)));
        return rows.ToArray();
    }
    public long ForeignSince(DateOnly start, DateOnly end, string? exe = null)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(SUM(sent+received),0) FROM traffic WHERE day BETWEEN $a AND $b AND zone=1"
            + (exe == null ? "" : " AND exe=$exe COLLATE NOCASE");
        cmd.Parameters.AddWithValue("$a",start.DayNumber);
        cmd.Parameters.AddWithValue("$b",end.DayNumber);
        if (exe != null) cmd.Parameters.AddWithValue("$exe",exe);
        return (long)cmd.ExecuteScalar()!;
    }
    public static AppUsage[] GroupApps(IEnumerable<TrafficRow> rows) =>
        rows.GroupBy(x => (x.App.ToUpperInvariant(), x.Exe.ToUpperInvariant()))
            .Select(g => new AppUsage(g.First().App,
                g.Where(r => r.Zone == TrafficZone.Russia).Sum(r => r.Total),
                g.Where(r => r.Zone == TrafficZone.Foreign).Sum(r => r.Total),
                g.Where(r => r.Zone == TrafficZone.Local).Sum(r => r.Total),
                g.Where(r => r.Zone == TrafficZone.Unknown).Sum(r => r.Total),
                g.Sum(r => r.Sent), g.Sum(r => r.Received), g.First().Exe))
            .OrderByDescending(x => x.Foreign).ThenByDescending(x => x.Total).ToArray();

    public static void ExportCsv(string path, IEnumerable<TrafficRow> rows)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine("Дата;Час;Приложение;Путь;Страна;Категория;Отправлено_байт;Получено_байт;Всего_байт");
        foreach (var row in rows.OrderBy(x => x.Day).ThenBy(x => x.App).ThenBy(x => x.Country))
            writer.WriteLine(string.Join(";", row.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.Hour < 0 ? "" : row.Hour.ToString("00"), Escape(row.App), Escape(row.Exe), Escape(row.Country), ZoneName(row.Zone),
                row.Sent.ToString(CultureInfo.InvariantCulture), row.Received.ToString(CultureInfo.InvariantCulture),
                row.Total.ToString(CultureInfo.InvariantCulture)));
    }

    private static string Escape(string value)
    {
        // Protect spreadsheet users from formula injection by process/file names.
        if (value.Length > 0 && "=+-@\t\r\n".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static string ZoneName(TrafficZone zone) => zone switch
    {
        TrafficZone.Russia => "Россия", TrafficZone.Foreign => "Зарубежный",
        TrafficZone.Local => "Локальный", _ => "Не определён"
    };
}
