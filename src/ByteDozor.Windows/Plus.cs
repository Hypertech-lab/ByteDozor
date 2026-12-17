using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ByteDozor.Core;
using Forms=System.Windows.Forms;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal sealed class Meter : Window
{
    private readonly GameGraph graph=new();
    internal void ResetGraph()=>graph.Clear();
    private readonly TextBlock speed=new(){FontSize=18,FontWeight=FontWeights.SemiBold,Foreground=Brushes.Turquoise};
    private readonly TextBlock detail=new(){FontSize=13,Foreground=Brushes.White,Margin=new Thickness(0,5,0,0)};
    private readonly Border frame=new(){Background=new SolidColorBrush(Color.FromRgb(7,25,47)),BorderBrush=Brushes.Teal,BorderThickness=new Thickness(1),Padding=new Thickness(15,10,15,10),CornerRadius=new CornerRadius(13)};
    internal Meter(Action toggle)
    {
        WindowStyle=WindowStyle.None;AllowsTransparency=true;ShowInTaskbar=false;ShowActivated=false;
        ResizeMode=ResizeMode.NoResize;SizeToContent=SizeToContent.WidthAndHeight;Topmost=true;Background=Brushes.Transparent;
        var box=new StackPanel();
        box.Children.Add(speed);box.Children.Add(detail);box.Children.Add(graph);
        frame.Child=box;Content=frame;
        Loaded+=(_,_)=>{Left=SystemParameters.WorkArea.Right-ActualWidth-28;Top=SystemParameters.WorkArea.Top+36;};
        MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)toggle();else DragMove();};
        ToolTip="Перетащите для перемещения. Двойной щелчок скрывает виджет.";
    }
    internal void Update(PlusSettings options,MonitorState? state,LinkSample? ping,long today,long ads,Budget b,string stats,double? fps=null)
    {
        Opacity=Math.Clamp(options.Opacity,.35,1);
        frame.LayoutTransform=new ScaleTransform(Math.Clamp(options.Scale,.75,1.6),Math.Clamp(options.Scale,.75,1.6));
        speed.Text=state==null?"Сбор приостановлен":$"↓ {Format(state.Down)}/с    ↑ {Format(state.Up)}/с";
        string delay=ping?.PingMs is {} ms?$"{ms} мс ({ping.At.LocalDateTime:HH:mm})":"—";
        detail.Text=$"Пинг {delay}    ·    Сегодня {Format(today)}\nРеклама ≈ {ads:N0}    ·    Остаток "+(b.Limit>0?Format(Math.Max(0,b.Limit-b.Used)):"∞");
        detail.Visibility=options.WidgetDetails || stats!=""?Visibility.Visible:Visibility.Collapsed;
        graph.Visibility=options.GraphWidget && stats!=""?Visibility.Visible:Visibility.Collapsed;
        if(stats!="")
        {
            detail.Text=(options.WidgetDetails?detail.Text+"\n":"")+stats;
            if(options.GraphWidget)graph.Add(fps,ping==null || DateTimeOffset.Now-ping.At>TimeSpan.FromMinutes(2)?null:ping.PingMs);
        }
    }
}

public partial class MainWindow
{
    private NetworkLedger? ledger;
    private string provider="—";
    private Meter? widget;
    private Budget currentBudget;
    private readonly GameSession game=new();
    private readonly FamilyAccess access=new();
    private RunningApp? suggested,ignored;
    private bool hideOverlay,finishing,sampling;
    private long sampledAt,byteToday,idleSince,prevBlocked=-1,offerAt,speedAt,ipAt,alertAt;
    private readonly Queue<long> speeds=new();
    private LinkSample? checkedPing;
    private DateOnly trafficDay;
    private Dictionary<string,long> previousApps=[];
    private readonly Dictionary<string,long> background=[];
    private long downloaded;
    private void InitFeatures()
    {
        ledger=new(paths);
        desk=DeskData.Load(paths);
        InitLook();
        connections.Measured=(id,name,kind,bytes)=>{if(collecting)ledger.Sample(id,name,kind,bytes,Tip);};
        tray.BalloonTipClicked+=(_,_)=>{if(pendingApps.Count>0 && settings.Plus.AskApps && !settings.PrivateScreen){Restore();OpenCenter(12);}else if(suggested!=null && game.Active==null){Restore();OpenCenter(4);}};
        ipAt=Environment.TickCount64+900000;
    }
    private async Task FindProvider(PublicIp value,CancellationToken token)
    {
        provider="Определяем…";
        try
        {
            var name=await Task.Run(()=>Provider.Lookup(value.Address));
            if(token.IsCancellationRequested || closing.IsCancellationRequested || publicIp!=value || settings.PrivateScreen || !settings.ShowPublicIp)return;
            provider=name;
            IpCountry.ToolTip=value.CountryName+" · "+name;
            if(settings.Plus.History)ledger?.Address(new(DateTime.Now,value.Address.ToString(),name));
        }
        catch(Exception ex){provider="Не определён";paths.Log("Провайдер",ex);}
    }
    private void Tip(string title,string text)
    {
        desk.Note(title.StartsWith("Лимит")?"Лимиты":title=="Новое устройство"?"Устройства":title.Contains("игр",StringComparison.OrdinalIgnoreCase)?"Игры":"Сеть",title,text);
        if(!game.Quiet && tray.Visible && !closing.IsCancellationRequested)tray.ShowBalloonTip(6000,title,text,Forms.ToolTipIcon.Info);
    }
    private void ToggleWidget()
    {
        if(game.Overlay){hideOverlay=widget!=null;settings.Plus.Widget=false;}
        else settings.Plus.Widget=!settings.Plus.Widget;
        try{Paths.Write(paths.Settings,settings);}catch(Exception ex){Error("Виджет",ex);}
        UpdateWidget(ReadMonitorState());
    }
    private void UpdateWidget(MonitorState? state)
    {
        if(!settings.Plus.Widget && (!game.Overlay || hideOverlay))
        {widget?.Close();widget=null;return;}
        var ads=shield?.Stats.Totals(DateOnly.FromDateTime(DateTime.Today)).Today.Ads??0;
        widget??=new Meter(ToggleWidget);
        widget.Update(settings.Plus,state,connections.Quality.Latest,byteToday,ads,currentBudget,PlayCaption(),playStats?.Fps);
        if(!widget.IsVisible)widget.Show();
    }
    private void OwlState(MonitorState? state)
    {
        if(!IsVisible && companion==null)return;
        var blocked=shield?.Stats.Totals(DateOnly.FromDateTime(DateTime.Today)).Today.Total??0;
        bool asleep=(DateTime.Now.Hour is <7 or >=23) && idleSince!=0 && Environment.TickCount64-idleSince>45000;
        bool offline=ledger?.Online==false || connections.Adapters.Length==0;
        bool vpn=connections.Adapters.Any(x=>x.Kind.StartsWith("VPN"));
        Brush color=offline?Brushes.Tomato:currentBudget.Percent>=80?Amber:vpn?Brushes.MediumPurple:
            state!=null && state.Down+state.Up>=5000000?(Brush)FindResource("Cyan"):Mint;
        Eyes.Visibility=Visibility.Visible;
        bool threat=Environment.TickCount64<threatUntil;
        bool high=state!=null && state.Down+state.Up>=5000000;
        bool warning=capExceeded || currentBudget.Percent>=100;
        bool happy=Environment.TickCount64<happyUntil;
        asleep&=!threat && !warning && !happy;
        Frown.Visibility=threat?Visibility.Visible:Visibility.Collapsed;
        Spread.Visibility=high || happy?Visibility.Visible:Visibility.Collapsed;
        Mood.Text=threat || warning?"!":happy?"♥":asleep?"Z":"";
        EyeL.Fill=EyeR.Fill=threat?Brushes.OrangeRed:warning?Amber:color;
        var transform=Eyes.RenderTransform as ScaleTransform;
        if(transform==null)Eyes.RenderTransform=transform=new ScaleTransform(1,1,50,45);
        transform.ScaleY=asleep && !offline ? .13:1;
        Eyes.Opacity=asleep && !offline ? .55:.87;
        if(prevBlocked>=0 && blocked>prevBlocked && SystemParameters.ClientAreaAnimation)
            transform.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1,.05,TimeSpan.FromMilliseconds(110)){AutoReverse=true,FillBehavior=FillBehavior.Stop});
        MoodUpdate(blocked,offline,asleep,high,warning,threat,transform);
        prevBlocked=blocked;
    }
    private void PulseFeatures(MonitorState? state)
    {
        var now=Environment.TickCount64;
        ledger?.Refresh();
        ActivityPulse(state,now);
        if(settings.PrivateScreen && shield?.Stats.Journal==true)shield.Stats.Journal=false;
        if(!finishing && !access.Busy && !closing.IsCancellationRequested)_=access.Sync(FamilyAccess.Target(shield,DateTime.Now.Hour));
        if(now>=ipAt && settings.Plus.History && ipRequest==null)
        {
            ipAt=now+900000;
            addressChanged=true;RefreshConnection();
        }
        if(state!=null && state.Down+state.Up>1024)idleSince=0;
        else if(idleSince==0)idleSince=now;
        OwlState(state);
        UpdateWidget(state);
        if(shield!=null && Interlocked.Exchange(ref shield.Stats.Alert,null) is {} threat && now>=alertAt)
        {
            alertAt=now+30000;threatUntil=now+10000;
            desk.Note("Щит","Возможный фишинг","Заблокирован запрос к домену из списка угроз.");
            if(tray.Visible)tray.ShowBalloonTip(9000,"Возможный фишинг",settings.PrivateScreen?"Запрошен домен из списка фишинга. Не вводите данные.":$"Запрошен {threat}. Не вводите данные на этом сайте.",Forms.ToolTipIcon.Warning);
        }
        if(state!=null && settings.Plus.Alerts)
        {
            var ping=connections.Quality.Latest;
            if(ping!=checkedPing && ping?.PingMs>=150 && DateTimeOffset.Now-ping.At<TimeSpan.FromMinutes(1))
                Tip("Высокий пинг",$"{ping.PingMs} мс до проверяемого узла.");
            checkedPing=ping;
            speeds.Enqueue(state.Down);
            if(speeds.Count>15)speeds.Dequeue();
            if(speeds.Count==15 && now>=speedAt && speeds.Take(10).Average()>2000000 &&
                speeds.TakeLast(5).All(x=>x>50000 && x<speeds.Take(10).Average()*.25))
            {
                Tip("Снизилась скорость загрузки","Поток данных упал более чем на 75% за последние 10 секунд. Это может зависеть от источника.");
                speedAt=now+600000;
            }
        }
        else speeds.Clear();
        if(state==null){previousApps.Clear();downloaded=0;}
        else if(now>=sampledAt && !sampling)SampleApps();
        if(now<offerAt || game.Busy || finishing)return;
        offerAt=now+4000;
        if(game.Active!=null)
        {
            if(!game.Active.Alive() && game.Error=="")_=StopGame();
            return;
        }
        hideOverlay=false;
        if(suggested!=null && !suggested.Alive())suggested=null;
        if(ignored!=null && !ignored.Alive())ignored=null;
        var foreground=RunningApp.Foreground();
        if(foreground!=null && (foreground.Game(settings.Plus.Game) || settings.Plus.Games.ContainsKey(foreground.Path.ToUpperInvariant())) && suggested!=foreground && ignored!=foreground)
        {
            suggested=foreground;
            var key=foreground.Path.ToUpperInvariant();
            if(settings.Plus.AutoPlay.Contains(key) && settings.Plus.Games.TryGetValue(key,out var profile))
            {
                _=StartAutomatically(foreground,profile);return;
            }
            if(settings.Plus.Offers)Tip("Запущена игра · "+foreground.Name,"Нажмите, чтобы настроить игровой режим БайтДозора.");
        }
    }
    private async void SampleApps()
    {
        sampling=true;
        var previous=sampledAt;
        sampledAt=Environment.TickCount64+12000;
        try
        {
            var today=DateOnly.FromDateTime(DateTime.Today);
            var front=RunningApp.Foreground();
            var usage=await Task.Run(()=>TrafficStore.GroupApps(paths.Store.Snapshot(today,today,false).Where(x=>x.Zone!=TrafficZone.Local)));
            byteToday=usage.Sum(a=>a.Total);
            var apps=usage
                .GroupBy(x=>x.App,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.Sum(a=>a.Received),StringComparer.OrdinalIgnoreCase);
            if(closing.IsCancellationRequested)return;
            if(!collecting)return;
            MonitorApps(usage,today,sampledAt-previous);
            if(today!=trafficDay || sampledAt-previous>30000){previousApps.Clear();downloaded=0;trafficDay=today;}
            long bytes=0;
            foreach(var (name,value) in apps)
            {
                long delta=previousApps.Count==0?0:Math.Max(0,value-previousApps.GetValueOrDefault(name));
                bytes+=delta;
                if(delta>0 && front!=null && !Path.GetFileNameWithoutExtension(name).Equals(front.Name,StringComparison.OrdinalIgnoreCase))
                    background[name]=background.GetValueOrDefault(name)+delta;
            }
            Discover(apps);
            previousApps=apps;
            downloaded=bytes>5000000?downloaded+bytes:0;
            if(downloaded>=1000000000 && settings.Plus.Alerts)
            {
                Tip("Крупная загрузка","За непрерывную серию загрузок получено "+Format(downloaded)+".");downloaded=0;
            }
        }
        catch(Exception ex){paths.Log("Приложения",ex);}
        finally{sampling=false;}
    }
    private async Task StopGame()
    {
        ignored=game.Active;suggested=null;
        StopStats();
        await game.Stop();
        if(game.Error!="")Tip("Игровой режим",game.Error);
    }
    private bool DelayClosing(CancelEventArgs e)
    {
        if(finishing || economy.Pending || access.Applied!="" || access.Busy || game.Busy || game.Active!=null || shield?.Busy==true)
        {
            e.Cancel=true;
            if(!finishing)_=Finish();
            return true;
        }
        return false;
    }
    private async Task Finish()
    {
        finishing=true;
        await Task.Yield();
        while(economy.Busy || access.Busy || game.Busy || shield?.Busy==true)await Task.Delay(150);
        await economy.Sync([],false,true);
        await access.Sync("",true);
        await StopGame();
        finishing=false;
        if(economy.Pending)MessageBox.Show(this,economy.Problem+" Для снятия временных ограничений перезагрузите Windows.","Экономия");
        else if(access.Applied!="")MessageBox.Show(this,access.Error+" Для снятия правила можно перезагрузить Windows.","Семейное расписание");
        else if(game.Active==null)Close();
        else MessageBox.Show(this,game.Error,"Игровой режим");
    }
    private void Center_Click(object sender,RoutedEventArgs e)=>OpenCenter(settings.Plus.AskApps && !settings.PrivateScreen && pendingApps.Count>0?12:0);
    private async void OpenCenter(int index=0)
    {
        if(!ready || opening || ledger==null || !IsEnabled)return;
        opening=true;
        try
        {
            var now=DateTime.Now;
            var start=new DateOnly(now.Year,now.Month,1).AddMonths(-1);
            var rows=await Task.Run(()=>paths.Store.Snapshot(start,DateOnly.FromDateTime(now)));
            if(closing.IsCancellationRequested)return;
            var view=new CenterWindow(rows,settings,paths,connections,ledger,shield,game,index,desk,settings.PrivateScreen?"":publicIp?.Country??""){Owner=this};
            view.MonthSource=(from,to)=>paths.Store.Snapshot(from,to,false);
            view.Requests=pendingApps;view.Once=approvedOnce;
            view.PhoneStatus=PhoneStatus;view.ReplacePreferences=ReplaceSettings;
            view.CheckCounters=DiagnoseCounter;
            view.GameStats=PlayCaption;
            view.ScheduleStatus=()=>economy.Status;
            view.FamilyRules=access;
            view.ProviderName=()=>settings.ShowPublicIp && publicIp!=null?provider:"—";
            view.BackgroundUsage=()=>string.Join("     ·     ",background.OrderByDescending(x=>x.Value).Take(5).Select(x=>x.Key+"  "+Format(x.Value)));
            view.Suggestion=()=>suggested;
            view.EndGame=StopGame;
            view.Changed=()=>{if(settings.PrivateScreen)live?.Close();RefreshConnection();ApplyLook();nextCaps=0;UpdateWidget(ReadMonitorState());revision++;};
            view.ShowDialog();
        }
        catch(Exception ex){Error("Центр",ex);}
        finally{opening=false;}
    }
}
