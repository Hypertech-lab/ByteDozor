using System.Windows;
using System.Windows.Media;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

public partial class MainWindow
{
    private LiveWindow? live;
    private void Live_Click(object sender,RoutedEventArgs e)
    {
        if(!ready) return;
        if(live==null)
        {
            live=new LiveWindow(engine==null,settings.PrivateScreen);
            engine?.Watch(live.Buffer);
            live.Closed+=(_,_)=>{engine?.Watch(null);live=null;};
            live.Show();
        }
        if(live.WindowState==WindowState.Minimized) live.WindowState=WindowState.Normal;
        live.Activate();
    }
}

internal partial class LiveWindow : Window
{
    internal LiveBuffer Buffer {get;}=new();
    private sealed record Entry(string App,string Exe,string Address,string Port,string Country,
        long Received,long Sent,long Total)
    {
        public string Download=>Format(Received)+"/с";
        public string Upload=>Format(Sent)+"/с";
        public string TotalText=>Format(Total);
    }
    private readonly Dictionary<EndpointKey,Flow> totals=new();
    private Dictionary<EndpointKey,Flow> current=new();
    private sealed record SamplePoint(long Tick,Flow Rate,Dictionary<(string,string),Flow> Apps);
    private readonly List<SamplePoint> samples=new();
    private (string App,string Exe)? focus;
    private bool changing;
    private long last=Environment.TickCount64;
    private double elapsed=1;
    private bool ready,mini,limited;
    private readonly bool service;
    private Flow meter;
    private Rect previous;
    private WindowState beforeMini;
    private bool running;
    private static readonly EndpointKey other=new("Прочие","",null,0,"—",GeoResult.Unknown);

    internal LiveWindow(bool serviceMode,bool hideAddresses=false)
    {
        InitializeComponent();
        TitleBar.Attach(this);
        service=serviceMode;
        if(hideAddresses) Mode.Items.RemoveAt(1);
        ready=true;
        DrawTable();
    }
    internal void Sample(MonitorState? state,long? timestamp=null)
    {
        long now=timestamp??Environment.TickCount64;
        elapsed=Math.Max(.1,(now-last)/1000d);
        last=now;
        running=state!=null;
        current=new();
        var frame=Buffer.Drain();
        foreach(var (item,flow) in frame)
        {
            var key=totals.Count>=LiveBuffer.Capacity && !totals.ContainsKey(item)?other:item;
            if(key==other) limited=true;
            totals[key]=totals.GetValueOrDefault(key).Plus(flow);
            current[key]=current.GetValueOrDefault(key).Plus(flow);
            meter=meter.Plus(flow);
        }
        var rate=state==null?default:new Flow(state.Up,state.Down);
        var apps=new Dictionary<(string,string),Flow>();
        foreach(var (key,flow) in current)
        {
            var app=(key.App,key.Exe);
            apps[app]=apps.GetValueOrDefault(app).Plus(flow);
        }
        foreach(var (key,flow) in apps)
            apps[key]=new Flow((long)(flow.Sent/elapsed),(long)(flow.Received/elapsed));
        samples.Add(new(now,rate,apps));
        samples.RemoveAll(p=>now-p.Tick>60000);
        if(samples.Count>64) samples.RemoveAt(0);
        DrawGraph();
        if(!mini) DrawTable();
    }
    private void ResizeGraph(object sender,SizeChangedEventArgs e){if(ready) DrawGraph();}
    private void DrawGraph()
    {
        Flow Rate(SamplePoint sample)=>focus is {} app ? sample.Apps.GetValueOrDefault(app) : sample.Rate;
        var rate=samples.Count>0?Rate(samples[^1]):default;
        Down.Text=running?"↓  "+Format(rate.Received)+"/с":"↓  —";
        Up.Text=running?"↑  "+Format(rate.Sent)+"/с":"↑  —";
        All.Visibility=focus!=null && !mini?Visibility.Visible:Visibility.Collapsed;
        long peak=samples.Count==0?0:samples.Max(x=>Math.Max(Rate(x).Sent,Rate(x).Received));
        Peak.Text=running?"Пик за минуту   "+Format(peak)+"/с":"Нет свежих данных от счётчика";
        if(focus is {} selected) Peak.Text=selected.App+"   ·   "+Peak.Text;
        Peak.ToolTip=focus?.Exe;
        double width=Graph.ActualWidth,height=Math.Max(1,Graph.ActualHeight-4);
        var down=new PointCollection();
        var up=new PointCollection();
        foreach(var sample in samples)
        {
            var x=width*(1-(last-sample.Tick)/60000d);
            double Y(long bytes)=>2+height*(1-bytes/(double)Math.Max(1,peak));
            down.Add(new Point(x,Y(Rate(sample).Received)));
            up.Add(new Point(x,Y(Rate(sample).Sent)));
        }
        Download.Points=down;
        Upload.Points=up;
    }
    private void Activity_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if(changing || !ready) return;
        focus=Activity.SelectedItem is Entry row?(row.App,row.Exe):null;
        DrawGraph();
    }
    private void All_Click(object sender,RoutedEventArgs e)
    {
        focus=null;
        Activity.SelectedItem=null;
        DrawGraph();
    }
    private void Filter(object sender,RoutedEventArgs e)
    {
        if(!ready) return;
        All_Click(sender,e);
        DrawTable();
    }
    private void DrawTable()
    {
        bool detail=Mode.SelectedIndex==1;
        Ip.Visibility=Port.Visibility=detail?Visibility.Visible:Visibility.Collapsed;
        if(service)
        {
            Tools.Visibility=Activity.Visibility=Visibility.Collapsed;
            Reset.Visibility=Visibility.Collapsed;
            Note.Text="В режиме отдельной службы доступен только общий график. Адреса из службы не передаются.";
            return;
        }
        var term=Query.Text.Trim();
        bool Contains(string text)=>text.Contains(term,StringComparison.OrdinalIgnoreCase);
        var keys=totals.Keys.Where(k=>(Foreign.IsChecked!=true || k.Geo.Zone==TrafficZone.Foreign) &&
            (term.Length==0 || Contains(k.App) || Contains(k.Geo.Country) || Contains(k.Address?.ToString()??"") ||
            Contains(k.Protocol) || Contains(k.Port.ToString())));
        var rows=keys.GroupBy(k=>detail?k:new EndpointKey(k.App,k.Exe,null,0,"",default))
            .Select(g=>
            {
                Flow speed=default,volume=default;
                foreach(var key in g)
                {
                    speed=speed.Plus(current.GetValueOrDefault(key));
                    volume=volume.Plus(totals[key]);
                }
                var k=g.Key;
                string country=g.Select(x=>x.Geo.Country).Distinct().Take(2).Count()>1?"Разные":g.First().Geo.Country;
                return new Entry(k.App,k.Exe,k.Address?.ToString()??"—",k.Port>0?$"{k.Protocol} {k.Port}":k.Protocol,
                    country,(long)(speed.Received/elapsed),(long)(speed.Sent/elapsed),volume.Total);
            }).OrderByDescending(x=>x.Received+x.Sent).ThenByDescending(x=>x.Total).ToArray();
        var sorts=Activity.Items.SortDescriptions.ToArray();
        var selected=Activity.SelectedItem as Entry;
        changing=true;
        try
        {
            Activity.ItemsSource=rows;
            if(selected!=null) Activity.SelectedItem=rows.FirstOrDefault(x=>x.App==selected.App && x.Exe==selected.Exe &&
                x.Address==selected.Address && x.Port==selected.Port);
        }
        finally {changing=false;}
        foreach(var sort in sorts) Activity.Items.SortDescriptions.Add(sort);
        Meter.Text="Всего  "+Format(meter.Total);
        Note.Text=limited?"Достигнут предел адресов. Новые направления объединены в строке «Прочие».":
            totals.Count==0?"Ожидаем трафик. Откройте сайт или запустите видео.":
            "Выберите строку для графика всей программы. Фильтры меняют таблицу. Адреса остаются в памяти до сброса или закрытия окна.";
    }
    private void Reset_Click(object sender,RoutedEventArgs e)
    {
        Buffer.Drain();
        last=Environment.TickCount64;
        totals.Clear(); current.Clear(); samples.Clear();
        meter=default; limited=false; focus=null; running=false;
        Down.Text="↓  —"; Up.Text="↑  —";
        DrawGraph(); DrawTable();
    }
    private void Mini_Click(object sender,RoutedEventArgs e)
    {
        mini=!mini;
        if(mini)
        {
            beforeMini=WindowState;
            WindowState=WindowState.Normal;
            previous=new Rect(double.IsNaN(Left)?0:Left,double.IsNaN(Top)?0:Top,Width,Height);
            MinWidth=415; MinHeight=198;
            Width=460; Height=202;
        }
        else
        {
            MinWidth=790; MinHeight=485;
            Left=previous.Left; Top=previous.Top; Width=previous.Width; Height=previous.Height;
            WindowState=beforeMini;
        }
        Topmost=mini;
        Mini.Content=mini?"Развернуть":"Мини";
        Graph.Height=mini?54:88;
        Caption.Visibility=Tools.Visibility=Reset.Visibility=Activity.Visibility=Note.Visibility=
            mini?Visibility.Collapsed:Visibility.Visible;
        DrawGraph();
        if(!mini) DrawTable();
    }
}
