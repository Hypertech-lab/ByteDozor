using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed record CheckLine(string Name,string State,string Detail);
internal static class Health
{
    internal static string Verdict(bool? gateway,int dns,int web)
    {
        if(dns==0 && web==0)return gateway==false?"Проверьте соединение с роутером и состояние адаптера. Роутер может запрещать ICMP.":"Нет подтверждённого выхода в интернет. Проверьте DNS и подключение провайдера.";
        if(dns==0)return "Системный DNS не ответил на тестовые запросы. Сравните с результатами DNS через HTTPS.";
        if(web==0)return "DNS отвечает, но нет ответов HTTPS. Проверьте время Windows и настройки прокси.";
        if(web<3 || dns<3)return "Часть контрольных запросов не прошла. Смотрите результаты по узлам.";
        return "Контрольные узлы и системный DNS доступны.";
    }
    internal static async Task<CheckLine[]> Run(CancellationToken token)
    {
        var result=new List<CheckLine>();
        var gateway=NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==OperationalStatus.Up)
            .SelectMany(x=>x.GetIPProperties().GatewayAddresses).Select(x=>x.Address)
            .FirstOrDefault(x=>x.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork && GeoDatabase.IsLocal(x) && !x.Equals(IPAddress.Any));
        bool? answered=null;
        if(gateway!=null)
        {
            try
            {
                using var ping=new Ping();
                var response=await ping.SendPingAsync(gateway,TimeSpan.FromSeconds(2),cancellationToken:token);
                answered=response.Status==IPStatus.Success;
                result.Add(new("Шлюз Windows",answered==true?"Ответил":"Нет ответа",answered==true?response.RoundtripTime+" мс":"ICMP может быть запрещён"));
            }
            catch(PingException){result.Add(new("Шлюз Windows","Не проверен","Нет данных ICMP"));}
        }
        else result.Add(new("Шлюз Windows","Не найден","Нет локального шлюза IPv4"));
        using var http=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(4),MaxResponseContentBufferSize=65536};
        string[] hosts=["www.microsoft.com","github.com","ya.ru"];
        async Task<CheckLine> DnsTest(string label,string? url)
        {
            var samples=new List<double>();
            foreach(var host in hosts)
            {
                using var time=CancellationTokenSource.CreateLinkedTokenSource(token);
                time.CancelAfter(3500);
                try
                {
                    var sw=Stopwatch.StartNew();
                    if(url==null)
                    {
                        if((await Dns.GetHostAddressesAsync(host,time.Token)).Length==0)continue;
                    }
                    else
                    {
                        using var req=new HttpRequestMessage(HttpMethod.Get,url+host+"&type=A");
                        req.Headers.Accept.ParseAdd("application/dns-json");
                        using var response=await http.SendAsync(req,time.Token);
                        response.EnsureSuccessStatusCode();
                        using var data=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(time.Token));
                        if(data.RootElement.GetProperty("Status").GetInt32()!=0 || !data.RootElement.TryGetProperty("Answer",out _))continue;
                    }
                    samples.Add(sw.Elapsed.TotalMilliseconds);
                }
                catch(Exception) when(!token.IsCancellationRequested){}
            }
            return new(label,samples.Count+"/3",samples.Count==0?"Нет результатов":$"Среднее {samples.Average():N0} мс · разброс {samples.Max()-samples.Min():N0} мс");
        }
        async Task<CheckLine> Service(string host)
        {
            var sw=Stopwatch.StartNew();
            try
            {
                using var req=new HttpRequestMessage(HttpMethod.Head,"https://"+host);
                using var answer=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token);
                return new(host,"HTTP "+(int)answer.StatusCode,sw.ElapsedMilliseconds+" мс");
            }
            catch(Exception) when(!token.IsCancellationRequested){return new(host,"Нет ответа","HTTPS");}
        }
        var checks=await Task.WhenAll(DnsTest("DNS Windows",null),DnsTest("Cloudflare · DoH","https://cloudflare-dns.com/dns-query?name="),
            DnsTest("Google · DoH","https://dns.google/resolve?name="),Service(hosts[0]),Service(hosts[1]),Service(hosts[2]));
        result.AddRange(checks);
        result.Add(new("Заключение","",Verdict(answered,checks[0].State[0]-'0',checks.Count(x=>x.State.StartsWith("HTTP")))));
        return result.ToArray();
    }
}
internal static class Privacy
{
    internal static CheckLine[] Usage()
    {
        const string root=@"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        var result=new List<CheckLine>();
        foreach(var (kind,title) in new[]{("webcam","Камера"),("microphone","Микрофон")})
        {
            foreach(var (hive,scope) in new[]{(Registry.CurrentUser,"Пользователь"),(Registry.LocalMachine,"Компьютер")})
            {
                using var key=hive.OpenSubKey(root+kind);
                string policy=(key?.GetValue("Value") as string) switch{"Allow"=>"Разрешено","Deny"=>"Запрещено",_=>"Не указано"};
                result.Add(new(title,policy,scope));
                if(key==null)continue;
                void Read(RegistryKey parent,string name)
                {
                    using var sub=parent.OpenSubKey(name);
                    if(sub?.GetValue("LastUsedTimeStart") is not long started || started<=0)return;
                    var end=sub.GetValue("LastUsedTimeStop") as long?;
                    try{result.Add(new(title,end==0?"Возможно активно":DateTime.FromFileTime(started).ToString("dd.MM HH:mm"),Path.GetFileName(name.Replace('#','\\'))));}
                    catch(ArgumentOutOfRangeException){}
                }
                foreach(string name in key.GetSubKeyNames().Where(x=>x!="NonPackaged"))Read(key,name);
                using var win32=key.OpenSubKey("NonPackaged");
                if(win32!=null)foreach(var name in win32.GetSubKeyNames())Read(win32,name);
            }
        }
        foreach(var (hive,scope) in new[]{(Registry.CurrentUser,"Пользователь"),(Registry.LocalMachine,"Компьютер")})
        {
            using var key=hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if(key!=null)foreach(var label in key.GetValueNames())result.Add(new("Автозагрузка",scope,label));
        }
        foreach(var dir in new[]{Environment.SpecialFolder.Startup,Environment.SpecialFolder.CommonStartup})
        {
            var path=Environment.GetFolderPath(dir);
            if(Directory.Exists(path))foreach(var file in Directory.GetFiles(path))result.Add(new("Автозагрузка","Папка",Path.GetFileName(file)));
        }
        return result.ToArray();
    }
    internal static async Task<CheckLine[]> Signatures(IEnumerable<string> paths,CancellationToken token)
    {
        var apps=paths.Where(p=>Path.IsPathFullyQualified(p) && !p.StartsWith(@"\\") && p.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && p.Length<500 && File.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToArray();
        var results=new List<CheckLine>();
        foreach(var batch in apps.Chunk(15))
        {
            var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
                {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,WorkingDirectory=Environment.SystemDirectory};
            psi.Environment["BD_EXES"]=string.Join("|",batch);
            foreach(string arg in new[]{"-NoProfile","-NonInteractive","-Command"})psi.ArgumentList.Add(arg);
            psi.ArgumentList.Add("""
                $ErrorActionPreference='Stop'
                Import-Module (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\Modules\Microsoft.PowerShell.Security\Microsoft.PowerShell.Security.psd1')
                foreach($exe in $env:BD_EXES.Split('|')){
                    try { [Console]::WriteLine((Get-AuthenticodeSignature -LiteralPath $exe).Status.ToString()) }
                    catch { [Console]::WriteLine('Unavailable') }
                }
                """);
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);limit.CancelAfter(30000);
            using var process=Process.Start(psi)!;
            try
            {
                foreach(var file in batch)
                    results.Add(new(Path.GetFileName(file),await process.StandardOutput.ReadLineAsync(limit.Token)??"Unavailable",file));
                await process.WaitForExitAsync(limit.Token);
                if(process.ExitCode!=0)throw new IOException("Проверка Authenticode недоступна.");
            }
            finally{if(!process.HasExited)process.Kill();}
        }
        return results.ToArray();
    }
}
internal partial class CenterWindow
{
    private static DataGrid Checks()=>Table(277,("Компонент","Name",1.4),("Статус","State",1.25),("Подробности","Detail",2.4));
    private void DiagnosticsPage()
    {
        var grid=Checks();var hint=Hint("Запустите проверку, чтобы сравнить ответы DNS и HTTPS.");
        var history=Table(137,("Дата","Time",1),("Состояние","Title",1.6),("Подробности","Message",2));
        var lines=Array.Empty<CheckLine>();
        Page(Card("Диагностика сети",hint,Line(Btn("Проверить сеть",async ()=>{
            if(!Confirm("Проверить локальный шлюз и открыть контрольные соединения с Microsoft, GitHub, Яндексом, Cloudflare и Google DNS? Сервисы увидят ваш IP. Настройки сети не изменятся."))return;
            lines=await Task.Run(()=>Health.Run(stop.Token));
            grid.ItemsSource=lines[..^1];hint.Text=lines[^1].Detail;
            desk.Note("Сеть","Диагностика сети",hint.Text);
        },true),Act("Сохранить отчёт",()=>{
            if(lines.Length==0)throw new InvalidOperationException("Сначала проверьте сеть.");
            var p=new SaveFileDialog{FileName="ByteDozor-network.txt",Filter="Текст|*.txt"};
            if(p.ShowDialog(this)==true)File.WriteAllLines(p.FileName,new[]{"БайтДозор · "+DateTime.Now.ToString("g")}.Concat(lines.Select(x=>x.Name+"  "+x.State+"  "+x.Detail)).Concat(desk.Find("Сеть","").Take(20).Select(x=>x.Time+" "+x.Title)));
        })),grid,Hint("DoH включает затраты на HTTPS. На время Windows DNS влияет системный кэш. Ответ HTTP подтверждает доступность узла, включая ответы с ошибкой.")),
            Card("История сбоев и восстановления",history));
        refreshers.Add((14,()=>history.ItemsSource=desk.Find("Сеть","").Where(x=>x.Title is "Соединение потеряно" or "Интернет восстановлен" or "Диагностика сети").ToArray()));
    }
    private void PrivacyPage()
    {
        var grid=Checks();var text=Hint();var alerts=Flag("Сообщать о новых сетевых программах без подписи",Options.InspectSignatures);
        var hide=Flag("Режим презентации · скрывать адреса и отключать панель телефона",prefs.PrivateScreen);
        grid.SelectionChanged+=(_,_)=>text.Text=(grid.SelectedItem as CheckLine)?.Detail??"";
        void Open(string uri)=>Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});
        Page(Card("Приватность",hide,alerts,Act("Сохранить",()=>{
                if(alerts.IsChecked==true && !Options.InspectSignatures && !Confirm("Проверять подписи обнаруженных EXE средствами Windows? Возможны запросы Windows к службам сертификатов."))return;
                prefs.PrivateScreen=hide.IsChecked==true;Options.InspectSignatures=alerts.IsChecked==true;Save();Dispatcher.BeginInvoke(new Action(Close));
            },true)),
            Card("Камера, микрофон и автозагрузка",Hint("Доступные записи Windows о разрешениях и времени использования могут быть неполными. Список автозагрузки включает папки Startup и ключи Run. Управление выполняется в параметрах Windows."),
            Line(Btn("Показать записи",async ()=>grid.ItemsSource=await Task.Run(Privacy.Usage)),
                Btn("Проверить подписи",async ()=>{
                    if(Confirm("Проверить подписи до 100 сетевых программ средствами Windows? Возможны запросы служб сертификатов."))
                        grid.ItemsSource=await Privacy.Signatures(rows.OrderByDescending(x=>x.Day).Select(x=>x.Exe),stop.Token);
                })),grid,text,Line(Act("Камера",()=>Open("ms-settings:privacy-webcam")),Act("Микрофон",()=>Open("ms-settings:privacy-microphone")),Act("Автозагрузка",()=>Open("ms-settings:startupapps")))));
        if(prefs.PrivateScreen)((StackPanel)Pages.Children[15]).Children[1].IsEnabled=false;
    }
}
