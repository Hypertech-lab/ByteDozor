using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace ByteDozor.Windows;

internal sealed record UpdatePackage(string Product,string Version,long Size,string Sha256,string[] Notes)
{
    internal string Url=>$"{RussiaNetwork.Releases}v{Version}/ByteDozor-Setup-{Version}.exe";

    internal static UpdatePackage Parse(string catalog,Version version)
    {
        using var stream=typeof(UpdatePackage).Assembly.GetManifestResourceStream("ByteDozor.UpdatePublic")!;
        using var reader=new StreamReader(stream);
        using var verifier=ECDsa.Create();
        verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(reader.ReadToEnd()),out _);
        using var json=JsonDocument.Parse(catalog);
        var entry=json.RootElement.EnumerateArray().Single(x=>x.GetProperty("tag_name").GetString()=="v"+version && !x.GetProperty("draft").GetBoolean());
        return Verify(entry.GetProperty("update"),version,verifier);
    }

    internal static UpdatePackage Verify(JsonElement envelope,Version version,ECDsa key)
    {
        var payload=envelope.GetProperty("payload").GetBytesFromBase64();
        var signature=envelope.GetProperty("signature").GetBytesFromBase64();
        if(payload.Length>16384 || !key.VerifyData(payload,signature,HashAlgorithmName.SHA256))
            throw new InvalidDataException("Подпись выпуска не прошла проверку.");
        var result=JsonSerializer.Deserialize<UpdatePackage>(payload);
        if(result is not {Product:"ByteDozor-win-x64",Size:>=1000000 and <=180000000,Sha256.Length:64,Notes.Length:>0 and <=8}
           || result.Version!=version.ToString() || !result.Sha256.All(Uri.IsHexDigit)
           || result.Notes.Any(n=>string.IsNullOrWhiteSpace(n) || n.Length>350))
            throw new InvalidDataException("Неверные данные выпуска.");
        return result;
    }

    internal async Task CheckFile(Stream stream,CancellationToken token)
    {
        if(stream.Length!=Size || !Convert.ToHexString(await SHA256.HashDataAsync(stream,token).ConfigureAwait(false))
            .Equals(Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Контрольная сумма установщика не совпадает.");
    }

    // Keep the checked file open without write/delete sharing through process creation.
    internal async Task<FileStream> Download(IProgress<int> progress,CancellationToken token)
    {
        if(!Paths.InProgramFiles || System.Version.Parse(Version)<=ReleaseCheck.Current)
            throw new InvalidOperationException("Обновление доступно только для установленной программы.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var ct=timeout.Token;
        using var client=new HttpClient(RussiaNetwork.Handler());
        using var response=await client.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentLength is long length && length!=Size)throw new InvalidDataException("Неверный размер установщика.");
        using var input=await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        string file=Path.Combine(Paths.Installed,$"ByteDozor-update-{Guid.NewGuid():N}.exe");
        var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
        try
        {
            using(output)
            {
                var buffer=new byte[81920];
                int last=-1;
                while(true)
                {
                    int read=await input.ReadAsync(buffer,ct).ConfigureAwait(false);
                    if(read==0)break;
                    if(output.Position+read>Size)throw new InvalidDataException("Превышен размер установщика.");
                    await output.WriteAsync(buffer.AsMemory(0,read),ct).ConfigureAwait(false);
                    var percent=(int)(100*output.Position/Size);
                    if(percent!=last)progress.Report(last=percent);
                }
            }
            var locked=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,81920,true);
            try
            {
                await CheckFile(locked,ct).ConfigureAwait(false);
                var info=FileVersionInfo.GetVersionInfo(file);
                if(info.ProductName?.Trim()!="БайтДозор" || info.FileVersion?.Trim()!=Version+".0")
                    throw new InvalidDataException("Не совпадает версия установщика.");
                return locked;
            }
            catch{locked.Dispose();throw;}
        }
        catch{File.Delete(file);throw;}
    }

    internal static void ClearOldDownloads()
    {
        if(!Paths.InProgramFiles)return;
        foreach(var file in Directory.EnumerateFiles(Paths.Installed,"ByteDozor-update-*.exe"))
            if(Guid.TryParseExact(Path.GetFileNameWithoutExtension(file)["ByteDozor-update-".Length..],"N",out _))
                try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

internal static class UpdateSchedule
{
    internal static readonly TimeSpan Interval=TimeSpan.FromHours(6);
    internal static bool Notify(Preferences prefs,string version,DateTimeOffset now)=>
        prefs.CheckUpdates && prefs.SkippedRelease!=version &&
        (prefs.DeferredRelease!=version || now>=prefs.RemindAfter);

    internal static void Remember(Preferences prefs,string version,bool skip,DateTimeOffset now)
    {
        prefs.SkippedRelease=skip?version:"";
        prefs.DeferredRelease=skip?"":version;
        prefs.RemindAfter=now+Interval;
    }
}
