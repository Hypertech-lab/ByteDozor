using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using QRCoder;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal sealed record LanAddress(IPAddress Address,IPAddress Mask,string Name)
{
    public override string ToString()=>Name+" · "+Address;
    internal bool Accepts(IPAddress other)
    {
        var a=Address.GetAddressBytes();var b=other.GetAddressBytes();var m=Mask.GetAddressBytes();
        return b.Length==4 && m.Length==4 && m[0]==255 && Enumerable.Range(0,4).All(i=>(a[i]&m[i])==(b[i]&m[i]));
    }
    private static bool Private(byte[] b)=>b.Length==4 && (b[0]==10 || b[0]==192 && b[1]==168 || b[0]==172 && b[1] is >=16 and <=31);
    internal static LanAddress[] Choices()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)
        .OrderByDescending(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses.Where(a=>Private(a.Address.GetAddressBytes())).Select(a=>new LanAddress(a.Address,a.IPv4Mask,n.Name))).ToArray();
}

internal sealed class PhonePanel : IDisposable
{
    private readonly CancellationTokenSource life=new(TimeSpan.FromMinutes(30));
    private readonly TcpListener listener;
    private readonly X509Certificate2 certificate;
    private readonly LanAddress local;
    private readonly SemaphoreSlim slots=new(5);
    private readonly string invitation=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly string session=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly object gate=new();
    private readonly Func<string,IPAddress,Task<string?>> respond;
    private IPAddress? peer;
    private bool asking;
    private readonly DateTimeOffset validUntil=DateTimeOffset.UtcNow.AddMinutes(3);
    private readonly string authority;
    internal string Link=>"https://"+authority+"/#"+invitation;
    internal string Fingerprint=>certificate.GetCertHashString(HashAlgorithmName.SHA256);
    internal bool Expired=>life.IsCancellationRequested || peer==null && DateTimeOffset.UtcNow>validUntil;
    internal string State=>peer==null?"Ожидаем подтверждения · QR действует 3 минуты":"Подключено · "+peer;
    internal PhonePanel(LanAddress lan,Func<string,IPAddress,Task<string?>> callback)
    {
        local=lan;respond=callback;
        using var key=RSA.Create(2048);
        var request=new CertificateRequest("CN=ByteDozor LAN",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(lan.Address);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},false));
        using var temp=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-2),DateTimeOffset.UtcNow.AddHours(1));
        certificate=X509CertificateLoader.LoadPkcs12(temp.Export(X509ContentType.Pfx),null);
        listener=new(lan.Address,0){ExclusiveAddressUse=true};
        try{listener.Start(6);}catch{certificate.Dispose();throw;}
        authority=listener.LocalEndpoint.ToString()!;
        life.Token.Register(listener.Stop);
        _=CloseUnused();
        _=Task.Run(Serve);
    }
    private async Task CloseUnused()
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(3),life.Token);
            lock(gate)if(peer==null)life.Cancel();
        }
        catch(OperationCanceledException){}
    }
    private async Task Serve()
    {
        try
        {
            while(!Expired)
            {
                await slots.WaitAsync(life.Token);
                var socket=await listener.AcceptTcpClientAsync(life.Token);
                _=Handle(socket);
            }
        }
        catch(Exception){life.Cancel();}
        finally{listener.Stop();}
    }
    private static bool Match(string token,string expected)=>CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token),Encoding.ASCII.GetBytes(expected));
    private async Task<string?> Execute(string action,string token,IPAddress remote)
    {
        bool pair=action=="/pair";
        if(!local.Accepts(remote) || Expired)return null;
        lock(gate)
        {
            if(pair)
            {
                if(peer!=null || asking || !Match(token,invitation))return null;
            }
            else if(action is not ("/view" or "/shield") || !remote.Equals(peer) || !Match(token,session) || asking)return null;
            if(action!="/view")asking=true;
        }
        try
        {
            var answer=await respond(action,remote);
            if(Expired || answer==null)return null;
            if(!pair)return answer;
            lock(gate)peer=remote;
            return JsonSerializer.Serialize(new{session});
        }
        finally{if(action!="/view")lock(gate)asking=false;}
    }
    private async Task Handle(TcpClient client)
    {
        using(client)
        try
        {
            if(client.Client.RemoteEndPoint is not IPEndPoint source || !local.Accepts(source.Address))return;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            timeout.CancelAfter(10000);
            using var ssl=new SslStream(client.GetStream());
            await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=certificate,EnabledSslProtocols=System.Security.Authentication.SslProtocols.Tls12|System.Security.Authentication.SslProtocols.Tls13},timeout.Token);
            byte[] data=new byte[8192];int n=0;
            while(n<data.Length)
            {
                int len=await ssl.ReadAsync(data.AsMemory(n),timeout.Token);
                if(len==0)return;n+=len;
                if(data.AsSpan(0,n).IndexOf("\r\n\r\n"u8)>=0)break;
            }
            if(!data.AsSpan(0,n).EndsWith("\r\n\r\n"u8))return;
            var lines=Encoding.ASCII.GetString(data,0,n).Split("\r\n");
            string Header(string key)=>lines.Skip(1).SingleOrDefault(l=>l.StartsWith(key+":",StringComparison.OrdinalIgnoreCase))?[(key.Length+1)..].Trim()??"";
            if(Header("Host")!=authority || Header("Transfer-Encoding")!="" || Header("Content-Length") is not ("" or "0"))return;
            var req=lines[0].Split(' ');
            if(req.Length!=3 || req[2]!="HTTP/1.1")return;
            bool html=req[0]=="GET" && req[1]=="/";
            string? body=html?Page:null;
            if(req[0]=="POST" && Header("Origin")=="https://"+authority && Header("Authorization") is string auth && auth.StartsWith("Bearer ",StringComparison.Ordinal))
            {
                timeout.CancelAfter(50000);
                body=await Execute(req[1],auth[7..],source.Address).WaitAsync(timeout.Token);
            }
            string status=body==null?"403 Forbidden":"200 OK";
            byte[] bytes=Encoding.UTF8.GetBytes(body??"{}");
            string head=$"HTTP/1.1 {status}\r\nContent-Type: {(html?"text/html":"application/json")}; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Frame-Options: DENY\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'\r\nConnection: close\r\n\r\n";
            await ssl.WriteAsync(Encoding.ASCII.GetBytes(head),timeout.Token);
            await ssl.WriteAsync(bytes,timeout.Token);
        }
        catch(Exception){}
        finally{slots.Release();}
    }
    private const string Page="""
        <!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <title>БайтДозор</title><style>body{font:16px system-ui;background:#071327;color:#f3faff;margin:6vw auto;padding:0 6vw;max-width:520px}
        h2,button{color:#46ebc9}section{padding:20px;margin:16px 0;background:#12294b;border-radius:20px}strong{font-size:1.45rem}pre{font:inherit;white-space:pre-wrap;line-height:1.8}button{background:#143c49;border:1px solid;border-radius:12px;font:inherit;padding:14px;width:100%}</style>
        <h2>БайтДозор</h2><p id="state">Подтвердите подключение на компьютере</p>
        <main hidden><section><strong id="speed"></strong><p id="today"></p></section><section><b>Программы сегодня</b><pre></pre></section><button></button></main>
        <script>
        const q=x=>document.querySelector(x), state=q('#state'), button=q('button');
        let key=location.hash.slice(1),pending=false;history.replaceState(null,'','/');
        async function call(path){const res=await fetch(path,{method:'POST',headers:{Authorization:'Bearer '+key}});if(!res.ok)throw Error();return res.json()}
        async function show(){if(pending)return;try{const d=await call('/view');q('main').hidden=false;state.textContent='Подключено · '+d.shield;q('#speed').textContent=d.speed;q('#today').textContent=d.today;q('pre').textContent=d.apps;button.textContent=d.action;button.disabled=!d.action}catch{state.textContent='Нет связи. Проверьте сеанс на компьютере.'}}
        button.onclick=async()=>{pending=true;button.disabled=true;state.textContent='Подтвердите на компьютере';try{await call('/shield')}catch{}pending=false;show()};
        (async()=>{try{key=(await call('/pair')).session;await show();setInterval(show,4000)}catch{state.textContent='Подключение не подтверждено. Получите новый QR-код.'}})();
        </script></html>
        """;
    public void Dispose(){life.Cancel();certificate.Dispose();}
}
internal partial class CenterWindow
{
    internal Func<string,string> PhoneStatus=_=>"{}";
    private void PhonePage()
    {
        PhonePanel? server=null;
        var address=new ComboBox{Width=320,MinHeight=33};
        var qr=new Image{Width=244,Height=244,Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Left};
        var label=Hint();var fingerprint=Hint();
        void Stop()
        {
            server?.Dispose();server=null;qr.Source=null;qr.Visibility=Visibility.Collapsed;
            fingerprint.Text="";label.Text="Панель выключена.";
        }
        Closed+=(_,_)=>Stop();Stop();
        async Task<string?> Answer(string action,IPAddress remote)
        {
            if(stop.IsCancellationRequested || prefs.PrivateScreen || server==null || server.Expired)return null;
            if(action=="/pair")return Confirm($"Открыть телефону {remote} доступ к скорости, названиям активных программ и расходу трафика на 30 минут?")?"ok":null;
            if(action=="/shield")
            {
                if(shield==null || busy || shield.Busy)return null;
                bool resume=shield.Paused;
                if(!resume && (!shield.Active || shield.Rules.Family!=0 || shield.Rules.ScheduledApp!=""))return null;
                if(!Confirm($"Запрос телефона {remote}. "+(resume?"Возобновить работу Щита?":"Приостановить Щит на 5 минут?")))return null;
                await Work(()=>resume?shield.Resume():shield.Pause(5));
            }
            return PhoneStatus(shield==null?"":shield.Paused?"Возобновить Щит":shield.Active && shield.Rules.Family==0 && shield.Rules.ScheduledApp==""?"Пауза Щита на 5 минут":"");
        }
        Page(Card("Телефон в домашней сети",Hint("Только для доверенной сети. Панель доступна до 30 минут, пока открыт Центр. БайтДозор не создаёт разрешающих правил брандмауэра. Выберите локальный адрес компьютера."),
            Line(address,Act("Обновить",()=>{address.ItemsSource=LanAddress.Choices();address.SelectedIndex=0;})),
            Line(Act("Создать QR-код",()=>{
                if(address.SelectedItem is not LanAddress chosen)throw new InvalidOperationException("Не найден частный адрес. Проверьте подключение.");
                if(!Confirm("Запустить временную панель HTTPS в выбранной локальной сети? Подключение и каждое действие со Щитом требуют подтверждения на компьютере."))return;
                Stop();
                PhonePanel? owner=null;
                owner=server=new PhonePanel(chosen,(a,ip)=>Dispatcher.InvokeAsync(()=>owner==server?Answer(a,ip):Task.FromResult<string?>(null)).Task.Unwrap());
                using var code=QRCodeGenerator.GenerateQrCode(server.Link,QRCodeGenerator.ECCLevel.M);
                using var png=new PngByteQRCode(code);using var stream=new MemoryStream(png.GetGraphic(8));
                var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
                qr.Source=bitmap;qr.Visibility=Visibility.Visible;
                fingerprint.Text="Сверьте SHA-256 временного сертификата на телефоне перед подключением. Если сверка невозможна, отмените соединение.\n"+server.Fingerprint;
            },true),Act("Закрыть доступ",Stop)),label,qr,fingerprint),
            Card("Как работает сопряжение",Hint("Отсканируйте код обычной камерой. Сертификат создаётся для одного сеанса, поэтому браузер может показать предупреждение. Не устанавливайте сертификат в систему. Подтвердите устройство на компьютере. При перезагрузке страницы понадобится новый код.")));
        if(prefs.PrivateScreen){Pages.Children[16].IsEnabled=false;label.Text="Отключено в режиме презентации.";return;}
        bool loaded=false;
        refreshers.Add((16,()=>{
            if(!loaded){loaded=true;try{address.ItemsSource=LanAddress.Choices();address.SelectedIndex=0;}catch(Exception ex){label.Text=ex.Message;}}
            if(server?.Expired==true)Stop();
            if(server!=null){label.Text=server.State;if(server.State.StartsWith("Подключено"))qr.Visibility=Visibility.Collapsed;}
        }));
    }
}
