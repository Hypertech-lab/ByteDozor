using System.Net.Http;

namespace ByteDozor.Windows;

internal static class Protection
{
    internal static readonly HashSet<string> Tracking=new(("analytics.google.com www.google-analytics.com google-analytics.com region1.google-analytics.com stats.g.doubleclick.net " +
        "mc.yandex.ru mc.yandex.com mc.webvisor.org top-fwz1.mail.ru counter.yadro.ru hit.ua top100.rambler.ru " +
        "pixel.wp.com stats.wp.com pixel.facebook.com analytics.twitter.com static.ads-twitter.com analytics.tiktok.com " +
        "api.mixpanel.com api-js.mixpanel.com cdn.mxpnl.com api.amplitude.com api2.amplitude.com cdn.amplitude.com " +
        "cdn.segment.com api.segment.io api.segment.com static.hotjar.com script.hotjar.com vars.hotjar.com " +
        "www.clarity.ms c.clarity.ms bat.bing.com sdk.appsflyer.com events.appsflyer.com app.adjust.com " +
        "api.smartlook.com recorder.smartlook.com rs.fullstory.com edge.fullstory.com static.mouseflow.com " +
        "cdn.heapanalytics.com heapanalytics.com in.hotjar.com t.contentsquare.net analytics.pinterest.com " +
        "px.ads.linkedin.com snap.licdn.com cdn.mouseflow.com www.statcounter.com c.statcounter.com").Split(' '));
    private static string[] Sites(string text)=>text.Split(' ').SelectMany(n=>new[]{n,"www."+n}).ToArray();
    internal static readonly string[][] Family=[
        Sites("vk.com vk.ru ok.ru tiktok.com instagram.com facebook.com x.com twitter.com web.telegram.org discord.com m.vk.com m.ok.ru"),
        Sites("youtube.com youtu.be m.youtube.com youtube-nocookie.com rutube.ru twitch.tv kinopoisk.ru ivi.ru netflix.com vkvideo.ru dzen.ru"),
        Sites("store.steampowered.com steamcommunity.com epicgames.com store.epicgames.com roblox.com battle.net games.yandex.ru minecraft.net"),
        Sites("pornhub.com xvideos.com xnxx.com xhamster.com redtube.com youporn.com onlyfans.com")];
    internal static HashSet<string> Parse(string source)
    {
        var result=new HashSet<string>(StringComparer.Ordinal);
        using var lines=new StringReader(source);
        while(lines.ReadLine() is {} row)
        {
            var name=row.Trim().ToLowerInvariant();
            if(name.Length is <4 or >253 || !name.Contains('.') || name.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='-' && c!='.'))continue;
            result.Add(name);
        }
        if(result.Count is <1000 or >900000 || result.Overlaps(["google.com","github.com","microsoft.com","yandex.ru"]))
            throw new InvalidDataException("Список антифишинга не прошёл проверку.");
        return result;
    }
}
internal sealed record BlockEvent(DateTime At,string Domain,string Type);
internal sealed partial class Shield
{
    private string PauseFile=>Path.Combine(root,"resume.json");
    private string ThreatFile=>Path.Combine(root,"phishing.txt");
    private sealed record PauseState(DateTimeOffset Until);
    private bool restricted;
    private bool disposed,loadingThreats;
    private DateTimeOffset nextRetry,nextThreat;
    private HashSet<string> threats=[];
    internal string ThreatStatus {get;private set;}="";
    internal DateTimeOffset? Until {get;private set;}
    internal bool Paused=>Until!=null;
    private void ReadExtras()
    {
        if(File.Exists(PauseFile) && Warning.Length==0)
        {
            try{Until=Paths.Read<PauseState>(PauseFile)?.Until;}
            catch{Warning="Не удалось прочитать таймер Щита.";}
        }
        if(Rules.Phishing && File.Exists(ThreatFile))
        {
            try
            {
                if(new FileInfo(ThreatFile).Length>24000000)throw new InvalidDataException();
                threats=Protection.Parse(File.ReadAllText(ThreatFile));
                nextThreat=File.GetLastWriteTimeUtc(ThreatFile).AddDays(1);
                ThreatStatus=$"Антифишинг · {threats.Count:N0} доменов";
            }
            catch{ThreatStatus="База недоступна";}
        }
        restricted=Rules.Restricted(DateTime.Now.Hour);
        if(Active && Warning.Length==0 && Rules.Family!=0)
        {
            var expected=Rules.Effective(feed);
            if(Protection.Family.SelectMany(x=>x).Any(x=>expected.Contains(x)!=active.Contains(x)))restricted=!restricted;
        }
        SyncThreats();
    }
    private void SyncThreats()
    {
        if(observer==null)return;
        observer.Threats=Rules.Phishing && Active ? threats : [];
        if(BrowserMode && !disposed)observer.Set([],Rules.Phishing && Active);
    }
    internal async Task UpdateThreats(CancellationToken token)
    {
        if(loadingThreats || !Rules.Phishing)return;
        loadingThreats=true;
        nextThreat=DateTimeOffset.UtcNow.AddHours(4);
        ThreatStatus="Загрузка базы антифишинга…";
        try
        {
            using var http=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})
                {Timeout=TimeSpan.FromSeconds(65),MaxResponseContentBufferSize=24000000};
            var source=await http.GetStringAsync("https://raw.githubusercontent.com/Phishing-Database/Phishing.Database/master/phishing-domains-ACTIVE.txt",token);
            var parsed=await Task.Run(()=>Protection.Parse(source),token);
            if(!Rules.Phishing || disposed)return;
            await File.WriteAllTextAsync(ThreatFile+".tmp",source,token);
            File.Move(ThreatFile+".tmp",ThreatFile,true);
            threats=parsed;
            SyncThreats();
            ThreatStatus=$"Антифишинг · {threats.Count:N0} доменов";
            nextThreat=DateTimeOffset.UtcNow.AddDays(1);
        }
        catch(Exception){ThreatStatus=$"Ошибка обновления антифишинга · доступно {threats.Count:N0} доменов";}
        finally{loadingThreats=false;}
    }
    internal async Task Pause(int minutes)
    {
        if(!Active || Busy || Paused || minutes is not (5 or 15 or 30) || Rules.Family!=0 || Rules.ScheduledApp.Length>0)
            throw new InvalidOperationException("Пауза доступна при включённом Щите без семейных ограничений.");
        var end=DateTimeOffset.UtcNow.AddMinutes(minutes);
        Paths.Write(PauseFile,new PauseState(end));
        try{await Change(null,false);Until=end;}
        catch{File.Delete(PauseFile);throw;}
    }
    internal async Task Resume()
    {
        if(!Paused)return;
        await Change(Rules,true);
        File.Delete(PauseFile);
        Until=null;
    }
    private async Task Schedule(CancellationToken token)
    {
        var now=DateTimeOffset.UtcNow;
        if(Busy || disposed || token.IsCancellationRequested || now<nextRetry)return;
        try
        {
            if(Until<=now)await Resume();
            if(!Active || Busy)return;
            if(Rules.Restricted(DateTime.Now.Hour)!=restricted)await Change(Rules,true);
            if(Rules.Phishing && now>=nextThreat && (Rules.Auto || threats.Count==0))_=UpdateThreats(token);
        }
        catch(Exception ex){Warning=ex.Message;nextRetry=now.AddMinutes(1);}
    }
}
