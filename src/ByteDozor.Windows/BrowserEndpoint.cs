using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ByteDozor.Windows;

// Only handles the PAC file and blocked requests. Never connects to a destination,
// never negotiates TLS, never persists request lines, paths, cookies or headers.
internal sealed partial class BrowserEndpoint : IDisposable
{
    private readonly TcpListener listener=new(IPAddress.Loopback,0);
    private readonly CancellationTokenSource stop=new();
    private readonly SemaphoreSlim slots=new(48,48);
    private readonly Action<string,string> hit;
    private readonly HashSet<string> blocked;
    private readonly byte[] pac;
    internal string Url {get;}
    internal int Port {get;}
    internal volatile bool Delivered;
    internal bool Running=>!stop.IsCancellationRequested;
    internal BrowserEndpoint(IEnumerable<string> names,Action<string,string> onHit)
    {
        blocked=new(names.Select(DomainPolicy.Normalize),StringComparer.Ordinal);
        hit=onHit;
        blocked.Add(CheckName);
        listener.ExclusiveAddressUse=true;
        listener.Start(128);
        try
        {
            Port=((IPEndPoint)listener.LocalEndpoint).Port;
            Url=$"http://127.0.0.1:{Port}/bytedozor/{Guid.NewGuid():N}.pac";
            var list=string.Join(",",blocked.Order(StringComparer.Ordinal).Select(n=>"\"$"+n+"\":1"));
            var script="var bd={"+list+"};\nfunction FindProxyForURL(url,host){\n"+
                "host=host.toLowerCase().replace(/\\.$/,'');\n"+
                "if(bd['$!'+host]===1)return 'DIRECT';var suffix=host,dot;while((dot=suffix.indexOf('.'))>=0){suffix=suffix.substring(dot+1);if(bd['$*.'+suffix]===1)return 'PROXY 127.0.0.1:"+Port+"';}"+
                "if(bd['$'+host]===1)return 'PROXY 127.0.0.1:"+Port+"';\nreturn 'DIRECT';\n}\n";
            if(script.Length>=1000000)throw new InvalidDataException("Слишком большой список для фильтра браузера.");
            pac=Encoding.ASCII.GetBytes(script);
            _=Serve();
        }
        catch{Dispose();throw;}
    }
    private async Task Serve()
    {
        var token=stop.Token;
        try
        {
            while(!token.IsCancellationRequested)
            {
                await slots.WaitAsync(token);
                var client=await listener.AcceptTcpClientAsync(token);
                _=Reply(client,token);
            }
        }
        catch(Exception){Dispose();}
    }
    private async Task Reply(TcpClient client,CancellationToken token)
    {
        using(client)
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token))
        try
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            var stream=client.GetStream();
            var buffer=new byte[16384];
            int count=0;
            while(count<buffer.Length)
            {
                int n=await stream.ReadAsync(buffer.AsMemory(count),timeout.Token);
                if(n==0)return;
                count+=n;
                if(buffer.AsSpan(0,count).IndexOf("\r\n\r\n"u8)>=0)break;
            }
            int end=buffer.AsSpan(0,count).IndexOf("\r\n"u8);
            if(end is <=0 or >8192)return;
            var request=Encoding.ASCII.GetString(buffer,0,end).Split(' ');
            if(request.Length!=3 || request[2] is not ("HTTP/1.0" or "HTTP/1.1"))return;
            if(await HandleProbe(request,buffer,count,stream,timeout.Token))return;
            bool config=request[0]=="GET" && request[1]==new Uri(Url).AbsolutePath;
            if(!config && Target(request[0],request[1]) is {} domain && DomainPolicy.Blocks(blocked,domain))
                hit(domain,DomainPolicy.Browser(Encoding.ASCII.GetString(buffer,0,count)));
            var header=config
                ? "HTTP/1.1 200 OK\r\nContent-Type: application/x-ns-proxy-autoconfig; charset=utf-8\r\nContent-Length: "+pac.Length
                : "HTTP/1.1 403 Forbidden\r\nContent-Length: 0";
            header+="\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(header),timeout.Token);
            if(config){await stream.WriteAsync(pac,timeout.Token);Delivered=true;}
        }
        catch(Exception){}
        finally{slots.Release();}
    }
    private static string? Target(string method,string target)
    {
        if(method=="CONNECT")
        {
            if(target.IndexOfAny(['/','\\','?','#','@'])>=0)return null;
            target="https://"+target;
        }
        if(!Uri.TryCreate(target,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo!="")return null;
        return uri.IdnHost.TrimEnd('.').ToLowerInvariant();
    }
    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
    }
}
