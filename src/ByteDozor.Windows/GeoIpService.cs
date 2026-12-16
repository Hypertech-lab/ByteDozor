using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed class GeoIpService(string dataDirectory)
{
    private readonly string databasePath = Path.Combine(dataDirectory, "dbip-country.csv.gz");

    public async Task<(GeoDatabase Db, string Label)> LoadAsync()
    {
        if (!File.Exists(databasePath))
            return (GeoDatabase.Empty, "GeoIP: база не установлена");
        var db = await Task.Run(() => GeoDatabase.Load(databasePath));
        return (db, $"GeoIP: {db.Count:N0} диапазонов · {File.GetLastWriteTime(databasePath):dd.MM.yyyy}");
    }

    public async Task<(GeoDatabase Db, string Label)> DownloadAsync(CancellationToken token)
    {
        Directory.CreateDirectory(dataDirectory);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        token = timeout.Token;
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        var temp = Path.Combine(dataDirectory, Guid.NewGuid() + ".csv.gz");
        try
        {
            for (int offset = 0; offset <= 1; offset++)
            {
                var month = DateTime.UtcNow.AddMonths(-offset).ToString("yyyy-MM", CultureInfo.InvariantCulture);
                var url = $"https://download.db-ip.com/free/dbip-country-lite-{month}.csv.gz";
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
                if (response.StatusCode == HttpStatusCode.NotFound && offset == 0) continue;
                response.EnsureSuccessStatusCode();
                await using (var output = File.Create(temp))
                await using (var input = await response.Content.ReadAsStreamAsync(token))
                    {
                    byte[] buffer = new byte[81920];
                    int count;
                    while ((count=await input.ReadAsync(buffer,token))>0)
                    {
                        if(output.Length+count > 64L*1024*1024) throw new InvalidDataException("Слишком большой архив GeoIP.");
                        await output.WriteAsync(buffer.AsMemory(0,count),token);
                    }
                }
                return await InstallAsync(temp, $"DB-IP {month}", token);
            }
            throw new IOException("Не удалось найти актуальный выпуск DB-IP.");
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public async Task<(GeoDatabase Db, string Label)> ImportAsync(string file, CancellationToken token)
    {
        Directory.CreateDirectory(dataDirectory);
        var temp = Path.Combine(dataDirectory, Guid.NewGuid() + ".csv.gz");
        try
        {
            await Task.Run(() => File.Copy(file, temp), token);
            return await InstallAsync(temp, "DB-IP (импорт)", token);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private async Task<(GeoDatabase Db, string Label)> InstallAsync(string temp, string label, CancellationToken token)
    {
        var db = await Task.Run(() => GeoDatabase.Load(temp), token);
        token.ThrowIfCancellationRequested();
        if (label.StartsWith("DB-IP 20",StringComparison.Ordinal) && db.Count < 100000)
            throw new InvalidDataException("Загруженная база DB-IP неполная. Старая версия сохранена.");
        File.Move(temp, databasePath, overwrite: true);
        File.SetLastWriteTimeUtc(databasePath, DateTime.UtcNow);
        return (db, $"{label} · {db.Count:N0} диапазонов");
    }
}
