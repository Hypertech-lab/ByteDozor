using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;
using Forms=System.Windows.Forms;

namespace ByteDozor.Windows;

public partial class MainWindow
{
    private readonly ConnectionHistory connections=new();
    private Shield? shield;
    private void Shield_Click(object sender,RoutedEventArgs e)=>ShowWatch(6);
    private bool opening;
    private void Watch_Click(object sender,RoutedEventArgs e)=>ShowWatch(0);
    private void Map_Click(object sender,RoutedEventArgs e)=>ShowWatch(1);

    private async void ShowWatch(int tab)
    {
        if(!ready || opening) return;
        opening=true;
        try
        {
            var now=DateTime.Now;
            var date=DateOnly.FromDateTime(now);
            var rows=await Task.Run(()=>paths.Store.Snapshot(date.AddDays(-34),date));
            if(closing.IsCancellationRequested || !IsVisible) return;
            var dialog=new WatchWindow(rows,now,settings,paths,connections,settings.PrivateScreen?null:publicIp?.Country,tab,shield){Owner=this};
            dialog.ShowDialog();
            if(dialog.ShowDay is {} day) OpenReport(new(day,day));
        }
        catch(Exception ex){Error("Мой дозор",ex);}
        finally{opening=false;}
    }
    private void MorningReport(DateOnly today,WatchSummary result)
    {
        settings.NightShown=today.ToString("yyyy-MM-dd");
        Paths.Write(paths.Settings,settings);
        if(game.Quiet || result.NightTotal==0) return;
        var app=result.Night.First();
        tray.ShowBalloonTip(9000,"Ночной дозор  ·  "+Format(result.NightTotal),
            $"С 23:00 до 07:00 больше всего у {app.App} — {Format(app.Total)}. Подробности в «Мой дозор».",Forms.ToolTipIcon.Info);
    }
}

internal partial class WatchWindow : Window
{
    private readonly TrafficRow[] rows;
    private readonly DateOnly today;
    private readonly Paths paths;
    private readonly Preferences prefs;
    private readonly ConnectionHistory history;
    private readonly string? home;
    private readonly DispatcherTimer clock=new(){Interval=TimeSpan.FromSeconds(2)};
    private readonly CancellationTokenSource stop=new();
    private bool ready,busy;
    internal DateOnly? ShowDay {get; private set;}
    private Brush ColorOf(string key)=>(Brush)FindResource(key);
    internal WatchWindow(TrafficRow[] snapshot,DateTime now,Preferences settings,Paths files,ConnectionHistory network,string? country,int tab,Shield? guard=null)
    {
        InitializeComponent();
        TitleBar.Attach(this);
        MaxHeight=SystemParameters.WorkArea.Height;
        MaxWidth=SystemParameters.WorkArea.Width;
        rows=snapshot; prefs=settings; paths=files; history=network;
        InitializeShield(guard);
        Interval.ItemsSource=LinkMonitor.Intervals.Select(m=>m==0?"Выключено":$"Каждые {m} мин").ToArray();
        Interval.SelectedIndex=Array.IndexOf(LinkMonitor.Intervals,Monitor.Minutes);
        today=DateOnly.FromDateTime(now);
        home=country;
        Neighbors.IsEnabled=!prefs.PrivateScreen;
        RenderSummary(WatchSummary.Create(rows,now,prefs.StartDay,prefs.Limit,prefs.PricePerGb));
        ready=true;
        EnableStartup.IsEnabled=DisableStartup.IsEnabled=Paths.InProgramFiles && !paths.ServiceMode;
        clock.Tick+=(_,_)=>{if(ShieldPage.Visibility==Visibility.Visible)DrawShield();else RefreshNetwork();};
        Closing+=(_,e)=>e.Cancel=busy;
        Closed+=(_,_)=>{clock.Stop();stop.Cancel();};
        SelectTab(tab);
    }
    private void Switch(object sender,RoutedEventArgs e)=>SelectTab(Tabs.Children.IndexOf((UIElement)sender));
    internal void SelectTab(int index)
    {
        if(busy) return;
        for(int i=0;i<Pages.Children.Count;i++)
        {
            Pages.Children[i].Visibility=index==i?Visibility.Visible:Visibility.Collapsed;
            ((Button)Tabs.Children[i]).Style=index==i?(Style)FindResource("ActionButton"):(Style)FindResource(typeof(Button));
        }
        clock.Stop();
        if(index==1) RenderMap();
        if(index==3) {RefreshNetwork();clock.Start();}
        if(index==4) LoadProfile();
        if(index==6){DrawShield();clock.Start();}
    }
    private void RenderSummary(WatchSummary s)
    {
        var b=s.Cycle;
        CycleLabel.Text=$"ЗАРУБЕЖНЫЙ ТРАФИК     {b.Start:dd.MM} — {b.End:dd.MM.yyyy}";
        Verdict.Text=s.Signal switch
        {
            Signal.Idle=>"Месячный лимит не задан",
            Signal.Critical=>"Лимит исчерпан",
            _=>s.Exhaustion is {} date?$"Лимит может закончиться {date:dd.MM}":$"По прогнозу хватит до {b.End:dd.MM}"
        };
        Verdict.Foreground=s.Signal==Signal.Critical?Brushes.Salmon:s.Exhaustion!=null?ColorOf("Amber"):ColorOf("Mint");
        Plan.Text="Потрачено "+Format(b.Used)+(b.Limit>0?$"    ·    Остаток {Format(s.Remainder)}    ·    По {Format(s.PerDay)} в день":"")+
            (prefs.PricePerGb>0?$"    ·    Стоимость {s.Cost:N2} ₽":"");
        Comparison.Text=Format(s.Today)+(s.Typical>0?$"   ·   {(s.Today/(double)s.Typical-1):+0%;-0%;0%} к среднему":"   ·   с полуночи");
        Cause.Text=(s.Typical==null?"Для среднего нужно 3 дня наблюдений.":$"Среднее за те же часы по {s.SampleDays} дн. — {Format(s.Typical.Value)}.")+
            (s.Growth==null?"":$" «{s.Growth.App}» → {PublicIp.PlaceName(s.Growth.Country)} — на {Format(s.Growth.Delta)} больше, чем вчера.");
        var saving=SavingsPlan.Estimate(b,today,s.Leaders.Sum(x=>x.Foreign),50).Savings;
        Savings.Text=s.Leaders.Length==0?"Нет данных":$"Около {Format(saving)} до {b.End:dd.MM}";
        TopApps.Text=s.Leaders.Length==0?"Здесь появятся самые активные программы.":"Если вдвое сократить будущий зарубежный трафик программ "+
            string.Join(" и ",s.Leaders.Select(x=>"«"+x.App+"»"))+".";
        var amounts=rows.Where(r=>r.Zone==TrafficZone.Foreign).GroupBy(x=>x.Day).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Total));
        var seen=rows.Select(r=>r.Day).ToHashSet();
        long max=Math.Max(1,amounts.Values.DefaultIfEmpty().Max());
        for(int i=34;i>=0;i--)
        {
            var d=today.AddDays(-i);
            var bytes=amounts.GetValueOrDefault(d);
            var strength=Math.Sqrt(bytes/(double)max);
            var button=new Button{Content=$"{d:dd.MM}   {d:ddd}",Margin=new Thickness(2),Padding=new Thickness(3,7,3,7),
                Foreground=Brushes.White,Background=new SolidColorBrush(Color.FromRgb(12,(byte)(40+90*strength),(byte)(70+48*strength))),
                BorderBrush=d==today?ColorOf("Mint"):ColorOf("Line"),IsEnabled=seen.Contains(d),
                ToolTip=$"{d:dd.MM.yyyy}   ·   {Format(bytes)}   ·   Открыть разбор"};
            button.MouseEnter+=(_,_)=>DayNote.Text=button.ToolTip.ToString();
            button.Click+=(_,_)=>{ShowDay=d;DialogResult=true;};
            Days.Children.Add(button);
        }
        DayNote.Text="Чем ярче день, тем больше расход. Нажмите дату для разбора. Приглушённые даты без записей.";
        NightLabel.Text=$"Последняя завершённая ночь    ·    {s.NightStart:dd.MM} 23:00 — {s.NightStart.AddDays(1):dd.MM} 07:00";
        NightVolume.Text=s.NightTotal>0?Format(s.NightTotal):"Нет записей за ночь";
        NightHint.Text=s.NightTotal>0?$"Больше всего у {s.Night[0].App}   ·   {Format(s.Night[0].Total)}   ·   Зарубежный трафик всех программ {Format(s.Night.Sum(x=>x.Foreign))}":"Для отчёта оставьте сбор включённым ночью.";
        NightGrid.ItemsSource=s.Night.Select(x=>new{x.App,x.Sent,x.Received,x.Foreign,x.Total,Down=Format(x.Received),Up=Format(x.Sent),Amount=Format(x.Total),Abroad=Format(x.Foreign)}).ToArray();
    }
}
