using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.IO;
using ByteDozor.Windows;
using ByteDozor.Core;

internal static class ProTests
{
    private static void Check(bool pass,string what)
    {
        if(!pass)throw new Exception(what);
        Console.WriteLine("PASS: "+what);
    }
    internal static async Task Run(string root)
    {
        var p=new Paths(Path.Combine(root,"pro"));p.Store.Load();
        var today=new DateOnly(2026,12,17);
        var other=new GeoResult(TrafficZone.Foreign,"DE");
        p.Store.Add(today,"browser",other,true,98,9,"demo",12);
        p.Store.Add(today,"browser",other,false,15,9,"demo",12);
        p.Store.Add(today,"browser",GeoResult.Local,false,400,9,"demo",12);
        p.Store.Add(today.AddDays(-7),"chat",other,false,500,19,"demo",56);
        Check(p.Store.Minutes(today).Single() is {Minute:552,Sent:98,Received:15},"minute counters combine directions without LAN");
        p.Store.Retain(today,0);
        Check(p.Store.Minutes(today.AddDays(-7)).Length==0 && p.Store.Snapshot().Sum(x=>x.Total)==1013,"minute retention independent of long-term totals");
        p.PreservePreviousVersion(null);
        Check(File.Exists(Path.Combine(p.Root,"Before-"+ReleaseCheck.Current,"traffic.db")),"pre-migration backup before schema changes");
        Check(Review.Spike(26000000,[100000,120000,390000,110000,90000]) && !Review.Spike(26000000,[5000000]),"upload threshold with baseline");
        Check(Health.Verdict(true,3,0).Contains("HTTPS") && Health.Verdict(false,0,0).Contains("роутер"),"diagnostics distinguishes web and gateway symptoms");
        Check(!DomainPolicy.Public(IPAddress.Loopback) && !DomainPolicy.Public(IPAddress.Parse("::ffff:192.168.1.1")) && !DomainPolicy.Public(IPAddress.Parse("169.254.169.254")),"custom lists exclude private addresses");
        foreach(var s in new[]{"https://localhost/","file:///bad","http://example.com/list","https://a:b@example.com/list"})
        {
            try{DomainPolicy.Validate(s);throw new Exception("invalid subscription URL accepted");}catch(InvalidDataException){}
        }
        Check(DomainPolicy.Validate("https://lists.example/test").Scheme=="https","custom list HTTPS only");
        Check(DomainPolicy.Browser("User-Agent: Chrome/109.0 Edg/109")=="Edge","browser statistics from reported client");
        var settings=new Preferences{Plus=new(){OwlStyle=2,AutoInstall=true,KeepDays=30,AutoPlay=["test"],Neighbors=true}};
        SettingsFile.Backup(p,settings,null);
        var restore=SettingsFile.Read(Path.Combine(p.Root,"restore.json"));
        Check(File.Exists(p.Store.Path+".bak") && restore.Preferences.Plus is {OwlStyle:2,AutoInstall:false,KeepDays:0,Neighbors:false} && restore.Preferences.Plus.AutoPlay.Count==0,"backup and import reset consent-dependent actions");
        Check(Emergency.Command(Guid.NewGuid().ToString("N"),false).ArgumentList.Last().Contains("finally") && new AccessRules.ScreenRule("","",4).Scope=="Общедоступная","timed firewall command cleanup and public profile without applying policies");
        var local=new LanAddress(IPAddress.Parse("192.168.1.15"),IPAddress.Parse("255.255.255.0"),"wifi");
        Check(local.Accepts(IPAddress.Parse("192.168.1.25")) && !local.Accepts(IPAddress.Parse("192.168.2.10")),"phone subnet boundary");
        using var qr=QRCoder.QRCodeGenerator.GenerateQrCode("https://127.0.0.1/#test",QRCoder.QRCodeGenerator.ECCLevel.M);
        using var png=new QRCoder.PngByteQRCode(qr);
        Check(png.GetGraphic(4).Length>64,"QR generated locally");
        await Phone();
    }
    private static async Task Phone()
    {
        int count=0;
        using var local=new PhonePanel(new(IPAddress.Loopback,IPAddress.Parse("255.255.255.0"),"test"),(a,i)=>{count++;return Task.FromResult<string?>(a=="/shield"?null:"{}");});
        var uri=new Uri(local.Link);
        using var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,ServerCertificateCustomValidationCallback=(_,cert,_,_)=>cert?.GetCertHashString(HashAlgorithmName.SHA256)==local.Fingerprint}){Timeout=TimeSpan.FromSeconds(8)};
        string origin=uri.GetLeftPart(UriPartial.Authority),key=uri.Fragment[1..];
        async Task<(int Code,string Body)> Post(string path,string secret,string? caller=null)
        {
            using var r=new HttpRequestMessage(HttpMethod.Post,origin+path);
            r.Headers.Add("Authorization","Bearer "+secret);
            r.Headers.Add("Origin",caller??origin);
            using var answer=await http.SendAsync(r);
            return ((int)answer.StatusCode,await answer.Content.ReadAsStringAsync());
        }
        var html=await http.GetStringAsync(origin+"/");
        Check(!html.Contains(key) && html.Contains("БайтДозор"),"phone TLS page pinned to ephemeral certificate");
        Check((await Post("/pair",key,"https://other.example")).Code==403 && (await Post("/view",key)).Code==403 && count==0,"unpaired requests and mismatched origin rejected");
        var pair=await Post("/pair",key);
        var session=JsonDocument.Parse(pair.Body).RootElement.GetProperty("session").GetString()!;
        Check((await Post("/pair",key)).Code==403 && (await Post("/view",session)).Code==200 && count==2,"one-time invitation and authenticated dashboard");
        Check((await Post("/shield",session)).Code==403 && count==3,"phone respects desktop rejection of shield request");
    }
}
