using System.Net;
using System.Net.Http;
using ByteDozor.Windows;

internal static class RussiaTests
{
    private static void Check(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
        Console.WriteLine("PASS: "+message);
    }
    internal static void Run()
    {
        using var handler=RussiaNetwork.Handler();
        Check(!handler.UseProxy && !handler.AllowAutoRedirect && !handler.UseCookies,"no external redirects, proxy or cookies");
        Check(new[]{"77.88.8.8","::ffff:77.88.8.8","178.255.127.89","188.93.16.211"}.All(x=>RussiaNetwork.Allowed(IPAddress.Parse(x))),"Russian service addresses");
        Check(new[]{"8.8.8.8","1.1.1.1","::ffff:8.8.8.8","::1","10.1.2.3","192.0.2.1","2606:4700:4700::1111"}.All(x=>!RussiaNetwork.Allowed(IPAddress.Parse(x))),"foreign, local and unknown address rejection");
        byte[] query=YandexDns.Query("ya.ru");
        byte[] answer=[..query,192,12,0,1,0,1,0,0,0,1,0,4,77,88,55,242];
        answer[2]=129;answer[3]=128;answer[7]=1;
        Check(YandexDns.Answer(query,answer) && !YandexDns.Answer(query,answer[..^1])
            && !YandexDns.Answer(YandexDns.Query("vk.ru"),answer),"DNS wire answer matches question and is complete");
        answer[3]=131;
        Check(!YandexDns.Answer(query,answer),"DNS NXDOMAIN is not a success");
    }
    internal static async Task Live()
    {
        Run();
        var ip=await PublicIp.GetAsync(default);
        Check(ip.Country.Length==2,"public IP from Selectel, country offline");
        using var client=new HttpClient(RussiaNetwork.Handler()){Timeout=TimeSpan.FromSeconds(7)};
        foreach(var h in new[]{"ya.ru","mail.ru","selectel.ru"})
        {
            Check(await YandexDns.Check(client,h,default),"Yandex DNS over HTTPS for "+h);
            using var reply=await client.SendAsync(new(HttpMethod.Head,"https://"+h),HttpCompletionOption.ResponseHeadersRead);
            Check((int)reply.StatusCode is >=200 and <400,"HTTPS "+h+" "+(int)reply.StatusCode);
        }
        var sample=await LineMeter.Run(0,default);
        Check(sample.Down>0 && sample.Up>0 && sample.Server==RussiaNetwork.MeterHost,"Selectel real download / upload");
    }
}
