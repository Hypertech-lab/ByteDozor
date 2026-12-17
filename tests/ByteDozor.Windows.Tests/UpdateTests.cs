using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using ByteDozor.Windows;

internal static class UpdateTests
{
    internal static async Task Run()
    {
        var prefs=new Preferences();
        var now=DateTimeOffset.UtcNow;
        if(!UpdateSchedule.Notify(prefs,"2.0.0",now))throw new Exception("update default");
        UpdateSchedule.Remember(prefs,"2.0.0",false,now);
        prefs=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(prefs))!;
        if(UpdateSchedule.Notify(prefs,"2.0.0",now.AddHours(5)) || !UpdateSchedule.Notify(prefs,"2.0.0",now.AddHours(6)))
            throw new Exception("reminder window");
        UpdateSchedule.Remember(prefs,"2.0.0",true,now);
        if(UpdateSchedule.Notify(prefs,"2.0.0",now.AddDays(2)) || !UpdateSchedule.Notify(prefs,"2.0.1",now))
            throw new Exception("skip is per release");
        if(UpdateSchedule.Notify(JsonSerializer.Deserialize<Preferences>("""{"CheckUpdates":false}""")!,"2.0.0",now))
            throw new Exception("saved opt-out");
        Console.WriteLine("PASS: default updates, opt-out, persisted reminder and version skip");

        using var signer=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var sample=new byte[1000000];
        var pkg=new UpdatePackage("ByteDozor-win-x64","2.0.0",sample.Length,Convert.ToHexString(SHA256.HashData(sample)),["Test"]);
        var data=JsonSerializer.SerializeToUtf8Bytes(pkg);
        var signature=signer.SignData(data,HashAlgorithmName.SHA256);
        JsonElement Envelope()=>JsonSerializer.SerializeToElement(new{payload=data,signature});
        var version=new Version(2,0,0);
        var good=UpdatePackage.Verify(Envelope(),version,signer);
        await good.CheckFile(new MemoryStream(sample),default);
        sample[21]=1;
        try{await good.CheckFile(new MemoryStream(sample),default);throw new Exception("tampered installer accepted");}
        catch(InvalidDataException){}
        try{UpdatePackage.Verify(Envelope(),new Version(3,0,0),signer);throw new Exception("version mismatch accepted");}
        catch(InvalidDataException){}
        data[0]^=1;
        try{UpdatePackage.Verify(Envelope(),version,signer);throw new Exception("tampered metadata accepted");}
        catch(InvalidDataException){}
        Console.WriteLine("PASS: reject changed packages, changed signed notes and wrong versions");
    }

    internal static async Task VerifyPublished(string source,string installer)
    {
        using var client=new HttpClient(RussiaNetwork.Handler()){Timeout=TimeSpan.FromMinutes(3)};
        var text=source=="online"?await client.GetStringAsync(RussiaNetwork.Releases+"index.json"):File.ReadAllText(source);
        var version=ReleaseCheck.Latest(text);
        var package=UpdatePackage.Parse(text,version);
        if(version!=ReleaseCheck.Current)throw new Exception("outdated catalog");
        using var file=File.OpenRead(installer);
        await package.CheckFile(file,default);
        if(source=="online")
        {
            using var data=new MemoryStream(await client.GetByteArrayAsync(package.Url));
            await package.CheckFile(data,default);
        }
        Console.WriteLine($"PASS: {source} verified manifest and installer {version} without executing");
    }
}
