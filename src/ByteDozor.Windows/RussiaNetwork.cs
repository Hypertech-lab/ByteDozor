using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal static class RussiaNetwork
{
    internal const string Site="https://bytedozor.ru/";
    internal const string MeterHost="speedtest.selectel.ru";
    internal const string Meter="https://"+MeterHost+"/";
    internal const string Download=Meter+"10MB";
    internal const string Upload=Meter+"empty.php";
    internal const string PublicAddress=Meter+"getIP.php";
    internal const string Dns="https://common.dot.dns.yandex.net/dns-query";
    internal const string Releases=Site+"releases/";
    internal static bool Allowed(IPAddress ip)=>DomainPolicy.Public(ip) && GeoIpService.Database.Lookup(ip).Zone==TrafficZone.Russia;

    internal static async Task<IPAddress[]> Resolve(string host,CancellationToken token)
    {
        var ips=await System.Net.Dns.GetHostAddressesAsync(host,token).ConfigureAwait(false);
        var allowed=ips.Where(Allowed).ToArray();
        if(allowed.Length==0)throw new IOException("У сервиса нет доступного российского IP по базе БайтДозора.");
        return allowed;
    }

    // Connect to the exact addresses checked above. TLS still validates the original host.
    internal static SocketsHttpHandler Handler(bool customList=false)=>new()
    {
        UseProxy=false,UseCookies=false,AllowAutoRedirect=false,
        PooledConnectionLifetime=TimeSpan.FromMinutes(2),
        ConnectCallback=async (context,token)=>{
            var uri=context.InitialRequestMessage.RequestUri!;
            if(uri.Scheme!=Uri.UriSchemeHttps || context.DnsEndPoint.Port!=443 ||
               (!customList && uri.IdnHost is not ("bytedozor.ru" or MeterHost or "common.dot.dns.yandex.net"
                    or "yandex.ru" or "ya.ru" or "mail.ru" or "selectel.ru")))
                throw new IOException("Запрос к этому узлу не разрешён.");
            var ips=await Resolve(context.DnsEndPoint.Host,token).ConfigureAwait(false);
            var socket=new Socket(SocketType.Stream,ProtocolType.Tcp){NoDelay=true};
            try
            {
                await socket.ConnectAsync(ips,443,token).ConfigureAwait(false);
                return new NetworkStream(socket,true);
            }
            catch{socket.Dispose();throw;}
        }
    };
}
