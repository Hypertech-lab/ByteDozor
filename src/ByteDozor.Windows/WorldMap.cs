using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal partial class WatchWindow
{
    internal sealed record Land(string Code,string Name,double[] Point,string Outline)
    {
        internal Point Center=>new(Point[0],Point[1]);
        internal Geometry Shape {get;}=Create(Outline);
        private static Geometry Create(string path)
        {
            var geometry=string.IsNullOrEmpty(path)?Geometry.Empty:Geometry.Parse(path);
            geometry.Freeze();
            return geometry;
        }
    }
    internal static readonly Lazy<Land[]> atlas=new(()=>
    {
        using var stream=typeof(WatchWindow).Assembly.GetManifestResourceStream("ByteDozor.World")!;
        return JsonSerializer.Deserialize<Land[]>(stream)!;
    });
    private void MapChanged(object sender,RoutedEventArgs e){if(ready)RenderMap();}
    private void RenderMap()
    {
        World.Children.Clear();Places.Children.Clear();
        var since=today.AddDays(MapPeriod.SelectedIndex switch {0=>0,1=>-6,_=>-29});
        var active=rows.Where(x=>x.Day>=since && x.Day<=today && x.Zone is TrafficZone.Foreign or TrafficZone.Russia)
            .GroupBy(x=>x.Country).OrderByDescending(g=>g.Sum(x=>x.Total)).ToDictionary(g=>g.Key,g=>g.ToArray());
        var lands=atlas.Value;
        var origin=lands.FirstOrDefault(x=>x.Code==home);
        MapTitle.Text=$"География трафика    ·    {Format(active.Values.Sum(g=>g.Sum(r=>r.Total)))}    ·    стран и территорий — {active.Count}";
        MapHint.Text=(origin==null?"Страна выхода неизвестна. Показаны только направления.":"Линии от текущей страны выхода условны. Маршрут пакетов может отличаться.")+
            " Без локальных и неопределённых адресов. Карта Natural Earth.";
        for(int i=0;i<1080;i+=90)World.Children.Add(new Line{X1=i,X2=i,Y2=488,Stroke=ColorOf("Line"),Opacity=.4});
        for(int i=0;i<488;i+=90)World.Children.Add(new Line{X2=1080,Y1=i,Y2=i,Stroke=ColorOf("Line"),Opacity=.4});
        var regionPaths=new Dictionary<string,System.Windows.Shapes.Path>();
        string Name(string code)=>lands.FirstOrDefault(x=>x.Code==code)?.Name??PublicIp.PlaceName(code);
        var routeLayer=new Canvas{Width=1080,Height=488,IsHitTestVisible=false};
        void Select(string code)
        {
            routeLayer.Children.Clear();
            var set=active.GetValueOrDefault(code)??[];
            FocusTitle.Text=Name(code)+"   ·   ↓ "+Format(set.Sum(x=>x.Received))+"    ↑ "+Format(set.Sum(x=>x.Sent));
            FocusApps.Text=set.Length==0?"Нет записей за выбранный период.":string.Join("    ·    ",TrafficStore.GroupApps(set)
                .OrderByDescending(x=>x.Total).Take(3).Select(x=>x.App+"  "+Format(x.Total)));
            foreach(var (key,path) in regionPaths)
                path.Fill=key==code?ColorOf("Amber"):active.ContainsKey(key)?Brushes.DarkCyan:ColorOf("Line");
            foreach(Button button in Places.Children)
                button.Foreground=button.Tag as string==code?ColorOf("Amber"):ColorOf("Primary");
            if(origin==null) return;
            foreach(var target in active.Keys.OrderByDescending(x=>x==code).Take(10))
            {
                var to=lands.FirstOrDefault(x=>x.Code==target);
                if(to==null || origin.Code==to.Code)continue;
                var a=origin.Center;var b=to.Center;
                var control=new Point((a.X+b.X)/2,Math.Max(4,Math.Min(a.Y,b.Y)-Math.Abs(a.X-b.X)*.18-20));
                var curve=new PathGeometry([new PathFigure(a,[new QuadraticBezierSegment(control,b,true)],false)]);
                curve.Freeze();
                bool focus=target==code;
                routeLayer.Children.Add(new System.Windows.Shapes.Path{Data=curve,Stroke=focus?ColorOf("Amber"):ColorOf("Cyan"),
                    StrokeThickness=focus?2.5:1.35,Opacity=focus?1:.5});
                if(!SystemParameters.ClientAreaAnimation) continue;
                var spot=new Ellipse{Width=7,Height=7,Margin=new Thickness(-3.5,-3.5,0,0),Fill=focus?ColorOf("Amber"):ColorOf("Mint")};
                var translate=new MatrixTransform();
                spot.RenderTransform=translate;
                routeLayer.Children.Add(spot);
                translate.BeginAnimation(MatrixTransform.MatrixProperty,new MatrixAnimationUsingPath{
                    PathGeometry=curve,Duration=TimeSpan.FromSeconds(3),RepeatBehavior=RepeatBehavior.Forever,AutoReverse=true});
            }
        }
        foreach(var land in lands)
        {
            var key=land.Code;
            var path=new System.Windows.Shapes.Path{Data=land.Shape,Fill=ColorOf("Line"),Stroke=ColorOf("Night"),StrokeThickness=.75,ToolTip=land.Name};
            World.Children.Add(path);
            if(key.Length!=2)continue;
            regionPaths[key]=path;
            path.Cursor=System.Windows.Input.Cursors.Hand;
            path.MouseLeftButtonUp+=(_,_)=>Select(key);
        }
        World.Children.Add(routeLayer);
        foreach(var (code,set) in active)
        {
            var button=new Button{Tag=code,Content=Name(code)+"   ·   "+Format(set.Sum(x=>x.Total)),Margin=new Thickness(0,2,0,2),
                Padding=new Thickness(4,8,4,8),ToolTip=Name(code)};
            button.Click+=(_,_)=>Select(code);
            Places.Children.Add(button);
            var land=lands.FirstOrDefault(l=>l.Code==code);
            if(land==null)continue;
            var dot=new Ellipse{Width=9,Height=9,Fill=ColorOf("Mint"),Stroke=ColorOf("Night"),ToolTip=land.Name,
                Cursor=System.Windows.Input.Cursors.Hand};
            Canvas.SetLeft(dot,land.Center.X-4.5);Canvas.SetTop(dot,land.Center.Y-4.5);
            dot.MouseLeftButtonUp+=(_,_)=>Select(code);
            World.Children.Add(dot);
        }
        if(active.Count>0)Select(active.Keys.FirstOrDefault(x=>x!=home)??active.Keys.First());
        else {FocusTitle.Text="Пока нет данных";FocusApps.Text="Выберите другой период или запустите сбор трафика.";}
    }
}
