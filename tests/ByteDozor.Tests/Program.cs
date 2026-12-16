using System.Net;
using System.Text;
using ByteDozor.Core;

var tests = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    tests++;
    Console.WriteLine("PASS: " + name);
}
GeoDatabase db = GeoDatabase.Read(new StringReader("""
    8.8.8.0,8.8.8.255,US
    5.255.255.0,5.255.255.255,RU
    2001:db9::,2001:db9::ffff,DE
    9.9.9.0,9.9.9.255,ZZ
    """));
GeoResult Lookup(string address) => db.Lookup(IPAddress.Parse(address));
Check(db.Count == 4, "ranges loaded");
Check(Lookup("5.255.255.0").Zone == TrafficZone.Russia, "inclusive Russian range start");
Check(Lookup("5.255.255.255").Zone == TrafficZone.Russia, "inclusive Russian range end");
Check(Lookup("8.8.8.8") == new GeoResult(TrafficZone.Foreign, "US"), "foreign IPv4");
Check(Lookup("8.8.9.0").Zone == TrafficZone.Unknown, "gap is unknown");
Check(Lookup("9.9.9.9").Zone == TrafficZone.Unknown, "unknown country code");
Check(Lookup("2001:db9::1") == new GeoResult(TrafficZone.Foreign, "DE"), "IPv6 interval");
Check(Lookup("2001:db9::1:0").Zone == TrafficZone.Unknown, "IPv6 outside interval");
Check(Lookup("::ffff:8.8.8.8").Zone == TrafficZone.Foreign, "mapped IPv4");
foreach (var address in new[] { "127.0.0.1", "10.0.1.3", "172.16.0.1", "192.168.1.1",
    "100.64.1.1", "169.254.0.1", "224.0.0.1", "::1", "fc00::1", "fe80::1", "ff02::1" })
    Check(Lookup(address).Zone == TrafficZone.Local, "local " + address);
Check(GeoDatabase.Empty.Lookup(IPAddress.Parse("8.8.8.8")).Zone == TrafficZone.Unknown, "database absent");
try
{
    GeoDatabase.Read(new StringReader("8.8.8.0,8.8.8.100,US\n8.8.8.100,8.8.8.255,RU"));
    throw new Exception("Expected overlap error");
}
catch (InvalidDataException) { Check(true, "overlapping ranges rejected"); }

var directory = Path.Combine(Path.GetTempPath(), "ByteDozor-test-" + Guid.NewGuid());
Directory.CreateDirectory(directory);
try
{
    var day = new DateOnly(2026, 12, 16);
    var path = Path.Combine(directory, "traffic.db");
    var store = new TrafficStore(path); store.Load();
    store.Add(day, "Browser", Lookup("8.8.8.8"), true, 100);
    store.Add(day, "Browser", Lookup("8.8.8.8"), false, 200);
    store.Add(day, "Browser", Lookup("5.255.255.1"), false, 900);
    store.Add(day, "Browser", Lookup("10.0.0.1"), true, 12);
    store.Add(day, "Browser", GeoResult.Unknown, false, 88);
    store.Add(day.AddDays(-1), "Browser", GeoResult.Local, true, 3);
    store.Add(day, "=formula", GeoResult.Unknown, true, 1);
    var grouped = TrafficStore.GroupApps(store.Snapshot(day, day));
    Check(grouped[0].App == "Browser", "foreign-first sorting");
    Check(grouped[0].Foreign == 300 && grouped[0].Russia == 900 &&
        grouped[0].Local == 12 && grouped[0].Unknown == 88, "zone totals");
    Check(grouped[0].Sent == 112 && grouped[0].Received == 1188 && grouped[0].Total == 1300, "direction totals");
    Check(store.Snapshot(day, day).Sum(r => r.Total) == 1301, "daily period");
    Check(store.Snapshot().Sum(r => r.Total) == 1304, "all-time period");
    store.Save();
    var restored = new TrafficStore(path);
    restored.Load();
    Check(restored.Snapshot().Sum(r => r.Total) == 1304, "persisted totals after restart");
    Parallel.For(0, 1000, _ => restored.Add(day, "Parallel", GeoResult.Local, true, 1));
    Check(restored.Snapshot().Single(r => r.App == "Parallel").Sent == 1000, "concurrent increments");
    restored.Save(); restored.Backup();
    Check(File.Exists(path + ".bak"), "snapshot backup");
    var again = new TrafficStore(path);
    again.Load();
    Check(again.Snapshot().Sum(r => r.Total) == 2304, "second persisted snapshot");
    var csv = Path.Combine(directory, "traffic.csv");
    TrafficStore.ExportCsv(csv, again.Snapshot());
    Check(File.ReadAllText(csv, Encoding.UTF8).Contains("\"'=formula\""), "CSV formula escaping");
    var legacy = Path.Combine(directory,"traffic.json");
    var migrated = new TrafficStore(Path.Combine(directory,"migration.db"));
    File.WriteAllText(legacy,"""[{"Day":"2026-12-16","App":"Old","Country":"US","Zone":1,"Sent":70,"Received":30}]""");
    migrated.Load(legacy);
    migrated.Load(legacy);
    Check(migrated.Snapshot().Single() is { Total:100, Hour:-1 }, "import once, preserve unknown hour");
    Check(migrated.ForeignSince(day,day)==100,"cycle includes legacy bytes");
    migrated.Add(day,"Browser",Lookup("8.8.8.8"),true,70,2,@"C:\A\Browser.exe");
    migrated.Add(day,"Browser",Lookup("8.8.8.8"),false,35,3,@"C:\B\Browser.exe");
    migrated.Add(day,"Browser",Lookup("8.8.8.8"),false,30,3,@"C:\A\Browser.exe");
    migrated.Save();
    Check(migrated.Snapshot().Length==4 && migrated.Snapshot(hourly:false).Length==3,"hour and day aggregation");
    Check(TrafficStore.GroupApps(migrated.Snapshot()).Length==3,"separate executables");
    Check(migrated.ForeignSince(day,day,@"C:\A\Browser.exe")==100,"app cycle");
    Check(migrated.ForeignSince(day.AddDays(1),day.AddDays(2))==0,"empty cycle");
    var backup = new TrafficStore(path+".bak");
    Check(backup.Snapshot().Sum(r=>r.Total)==2304,"read SQLite backup");
    var broken = new TrafficStore(Path.Combine(directory,"retry.db"));
    File.WriteAllText(legacy,"[");
    try {broken.Load(legacy); throw new Exception("Expected JSON error");}
    catch(System.Text.Json.JsonException) { Check(true,"invalid legacy rejected"); }
    File.WriteAllText(legacy,"""[{"Day":"2026-12-16","App":"Old","Country":"US","Zone":1,"Sent":1,"Received":3}]""");
    broken.Load(legacy);
    Check(broken.Snapshot().Single().Total==4,"migration retries after rollback");
    Check(Budget.PeriodStart(new DateOnly(2027,1,2),5)==new DateOnly(2026,12,5),"year rollover");
    Check(Budget.Calculate(new DateTime(2028,2,1),1,900000000,1).End.Day==29,"leap month");
    foreach(int threshold in new[]{50,80,90,100})
        Check(Budget.Calculate(DateTime.Now,1,threshold*10000000L,1).Threshold==threshold,"threshold "+threshold);
    Check(Budget.Calculate(DateTime.Now,1,10000000,0).Threshold==0,"limit disabled");
    var ranges=GeoDatabase.Read(new StringReader("8.0.0.0,8.0.0.3,US\n8.0.0.4,8.0.0.5,GB\n8.0.0.6,8.0.0.6,RU\n8.0.0.7,8.0.0.7,DE\n10.0.0.0,10.255.255.255,US\n2001:db9::,2001:db9::ff,DE"));
    Check(ranges.ForeignRanges().SequenceEqual(new[]{"8.0.0.0-8.0.0.5","8.0.0.7","2001:db9::-2001:db9::ff"}),"rule plan excludes Russia and LAN");
    if(args.Length>0)
    {
        var actual=GeoDatabase.Load(args[0]);
        Console.WriteLine($"DB-IP ranges {actual.Count}, foreign intervals {actual.ForeignRanges().Count()}");
        Check(actual.Count>100000,"real database");
        Check(actual.Lookup(IPAddress.Parse("8.8.8.8")).Zone==TrafficZone.Foreign,"real Google DNS");
        Check(actual.Lookup(IPAddress.Parse("77.88.8.8")).Zone==TrafficZone.Russia,"real Yandex DNS");
    }
}
finally { Directory.Delete(directory, true); }
Console.WriteLine($"All {tests} checks passed.");
