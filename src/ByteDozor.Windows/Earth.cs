using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;
using Land=ByteDozor.Windows.WatchWindow.Land;

namespace ByteDozor.Windows;

// Orthographic camera. The texture, hit test and animated arcs share longitude and latitude.
internal sealed class Earth : Grid
{
    private readonly DispatcherTimer clock=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(50)};
    private readonly MatrixTransform3D transform=new();
    private readonly GeometryModel3D model=new();
    private readonly Viewport3D space=new(){Camera=new OrthographicCamera(new(0,0,4),new(0,0,-1),new(0,1,0),2.48)};
    private readonly Ink ink;
    private double longitude=-32,tilt=36;
    private bool drag,moved,started;
    private Point last;
    private static Land[] Map=>WatchWindow.atlas.Value;
    private static readonly Brush[] colors=[Brushes.Turquoise,Brushes.Orange,Brushes.DeepSkyBlue,Brushes.Plum,Brushes.Coral];
    private bool rotating=SystemParameters.ClientAreaAnimation;
    internal bool Rotate {get=>rotating;set{rotating=value;if(value && IsVisible)clock.Start();}}
    internal string Selected="",Home="";
    internal Action<string> Pick=_=>{};
    private Dictionary<string,long> all=[],live=[];
    private class Ink(Earth globe):FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)=>globe.Paint(dc);
    }
    internal Earth()
    {
        Width=Height=366;ClipToBounds=true;
        Background=Brushes.Transparent;
        Children.Add(space);Children.Add(ink=new Ink(this){IsHitTestVisible=false});
        IsVisibleChanged+=(_,_)=>{
            if(!IsVisible){clock.Stop();return;}
            if(!started)Start();
            if(SystemParameters.ClientAreaAnimation)clock.Start();
        };
        clock.Tick+=(_,_)=>{if(Rotate && !drag)longitude-=.22;else if(!live.Values.Any(n=>n>0))return;Draw();};
        MouseLeftButtonDown+=(_,e)=>{last=e.GetPosition(this);drag=true;moved=false;CaptureMouse();};
        LostMouseCapture+=(_,_)=>drag=false;
        MouseMove+=(_,e)=>{
            if(!drag)return;
            var pos=e.GetPosition(this);
            var d=pos-last;
            if(!moved && d.Length<4)return;
            Rotate=false;moved=true;longitude+=d.X*.45;tilt=Math.Clamp(tilt+d.Y*.45,-88,88);last=pos;Draw();
        };
        MouseLeftButtonUp+=(_,e)=>{
            if(!drag)return;
            ReleaseMouseCapture();
            if(moved)return;
            var p=e.GetPosition(this);
            double x=(p.X-Width/2)*2.48/Width,y=(Height/2-p.Y)*2.48/Height;
            var near=Map.Where(l=>all.ContainsKey(l.Code)).Select(l=>new{l,v=transform.Matrix.Transform(Unit(l.Center))})
                .Where(r=>r.v.Z>0).OrderBy(r=>Math.Pow(r.v.X-x,2)+Math.Pow(r.v.Y-y,2)).FirstOrDefault();
            if(near!=null && Math.Pow(near.v.X-x,2)+Math.Pow(near.v.Y-y,2)<.003){Pick(near.l.Code);return;}
            if(x*x+y*y>1)return;
            var inv=transform.Matrix;inv.Invert();
            var v=inv.Transform(new Vector3D(x,y,Math.Sqrt(1-x*x-y*y)));
            var flat=new Point(540+Math.Atan2(v.X,v.Z)*540/Math.PI,270-Math.Asin(Math.Clamp(v.Y,-1,1))*540/Math.PI);
            if(Map.FirstOrDefault(l=>l.Shape.Bounds.Contains(flat) && l.Shape.FillContains(flat)) is {} hit)Pick(hit.Code);
        };
    }
    internal static Vector3D Unit(Point p)
    {
        double phi=(270-p.Y)*Math.PI/540,theta=(p.X-540)*Math.PI/540;
        return new(Math.Cos(phi)*Math.Sin(theta),Math.Sin(phi),Math.Cos(phi)*Math.Cos(theta));
    }
    private void Start()
    {
        started=true;
        var sphere=new MeshGeometry3D();
        for(int j=0;j<=60;j++)for(int i=0;i<=120;i++)
        {
            var v=Unit(new(i*9,j*9));sphere.Positions.Add(new(v.X,v.Y,v.Z));sphere.Normals.Add(v);
            sphere.TextureCoordinates.Add(new(i/120d,j/60d));
            if(j==60 || i==120)continue;
            int k=j*121+i;
            foreach(var t in new[]{k,k+121,k+1,k+1,k+121,k+122})sphere.TriangleIndices.Add(t);
        }
        sphere.Freeze();model.Geometry=sphere;model.Transform=transform;
        var scene=new Model3DGroup();
        scene.Children.Add(new AmbientLight(Color.FromRgb(116,130,161)));
        scene.Children.Add(new DirectionalLight(Colors.White,new(.4,-.6,-1)));
        scene.Children.Add(model);
        space.Children.Add(new ModelVisual3D{Content=scene});
        Texture();Draw();
    }
    private static Brush Shade(string code)=>colors[code.Sum(c=>(int)c)%colors.Length];
    private void Texture()
    {
        if(!started)return;
        var tile=new DrawingVisual();
        using(var dc=tile.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(9,47,84)),null,new(0,0,1080,540));
            var grid=new Pen(new SolidColorBrush(Color.FromRgb(24,70,105)),.6);
            for(int i=0;i<1080;i+=45)dc.DrawLine(grid,new(i,0),new(i,540));
            for(int i=0;i<540;i+=45)dc.DrawLine(grid,new(0,i),new(1080,i));
            var land=new SolidColorBrush(Color.FromRgb(42,103,132));
            var border=new Pen(new SolidColorBrush(Color.FromRgb(15,48,74)),.75);
            foreach(var l in Map)dc.DrawGeometry(l.Code==Selected?Brushes.PaleGoldenrod:all.ContainsKey(l.Code)?Shade(l.Code):land,border,l.Shape);
        }
        var bitmap=new RenderTargetBitmap(2160,1080,192,192,PixelFormats.Pbgra32);bitmap.Render(tile);bitmap.Freeze();
        var material=new DiffuseMaterial(new ImageBrush(bitmap));material.Freeze();model.Material=material;
    }
    internal void FocusCountry(string code)
    {
        Selected=code;
        if(Map.FirstOrDefault(l=>l.Code==code) is {} land)
        {longitude=180-land.Center.X/3;tilt=90-land.Center.Y/3;}
        Texture();Draw();
    }
    internal void Totals(Dictionary<string,long> values,Dictionary<string,long> recent)
    {
        bool changed=!values.Keys.ToHashSet().SetEquals(all.Keys);
        all=values;live=recent;
        if(changed)Texture();
        Draw();
    }
    private void Draw()
    {
        var m=Matrix3D.Identity;
        m.Rotate(new Quaternion(new(0,1,0),longitude));m.Rotate(new Quaternion(new(1,0,0),tilt));
        transform.Matrix=m;ink.InvalidateVisual();
    }
    private void Paint(DrawingContext dc)
    {
        double radius=Width/2.48;
        Point Screen(Vector3D v)=>new(Width/2+radius*v.X,Height/2-radius*v.Y);
        var home=Map.FirstOrDefault(l=>l.Code==Home);
        var m=transform.Matrix;
        var start=home==null?default:m.Transform(Unit(home.Center));
        foreach(var (code,amount) in all.OrderByDescending(x=>x.Value).Take(45))
        {
            var land=Map.FirstOrDefault(l=>l.Code==code);if(land==null)continue;
            var end=m.Transform(Unit(land.Center));
            if(end.Z>0)dc.DrawEllipse(Brushes.White,new Pen(Brushes.MidnightBlue,1.3),Screen(end),4,4);
            if(home==null || Home==code || start.Z<0 && end.Z<0)continue;
            bool moving=live.TryGetValue(code,out var diff) && diff>0;
            var pen=new Pen(Shade(code),.9+Math.Clamp(Math.Log10(Math.Max(1,moving?diff:amount))*.34,0,4));
            var outline=new Pen(Brushes.MidnightBlue,pen.Thickness+1.8);
            dc.PushOpacity(moving?1:.85);
            Point? prev=null;
            int pulse=(int)((Environment.TickCount64/70+code[0])%41);
            for(int j=0;j<=40;j++)
            {
                double t=j/40d;
                var v=start*(1-t)+end*t;
                if(v.Length<.001)continue;
                v.Normalize();v*=1+.16*Math.Sin(Math.PI*t);
                if(v.Z<0 && v.X*v.X+v.Y*v.Y<1){prev=null;continue;}
                var p=Screen(v);
                if(prev is {} a){dc.DrawLine(outline,a,p);dc.DrawLine(pen,a,p);}
                if(moving && j==pulse && SystemParameters.ClientAreaAnimation)dc.DrawEllipse(Brushes.White,null,p,3.5,3.5);
                prev=p;
            }
            dc.Pop();
        }
        if(home!=null && start.Z>0)dc.DrawEllipse(Brushes.Gold,new Pen(Brushes.White,1.5),Screen(start),5,5);
    }
}
internal partial class CenterWindow
{
    private sealed record LocationApp(string App,string Exe,string Volume);
    private void GlobePage(string home)
    {
        var earth=new Earth{Home=home};
        var day=DateOnly.FromDateTime(DateTime.Now);
        var current=rows.Where(x=>x.Day==day).ToArray();
        var map=WatchWindow.atlas.Value;
        var list=new ListBox{MinHeight=130,MaxHeight=265,Background=Brushes.Transparent,BorderThickness=new Thickness(0),DisplayMemberPath="Caption"};
        list.SetResourceReference(ForegroundProperty,"Primary");
        var table=Table(135,("Программа","App",1.4),("Сегодня","Volume",1),("Путь","Exe",2.7));
        var selected=Hint();var info=Hint();
        Dictionary<string,long> previous=[];
        string country="";
        void Apps()
        {
            var old=table.SelectedItem as LocationApp;
            selected.Text=(map.FirstOrDefault(x=>x.Code==country)?.Name??country)+"   ·   программы за сегодня";
            var apps=TrafficStore.GroupApps(current.Where(x=>x.Country==country)).OrderByDescending(x=>x.Total).Select(x=>new LocationApp(x.App,x.Exe,Format(x.Total))).ToArray();
            table.ItemsSource=apps;table.SelectedItem=apps.FirstOrDefault(a=>a.Exe==old?.Exe && a.App==old?.App);
        }
        void Pick(string code)
        {
            country=code;earth.Rotate=false;earth.FocusCountry(code);Apps();
        }
        earth.Pick=Pick;
        void Update()
        {
            var totals=current.Where(r=>r.Zone is TrafficZone.Foreign or TrafficZone.Russia && r.Country.Length==2)
                .GroupBy(x=>x.Country).ToDictionary(x=>x.Key,x=>x.Sum(r=>r.Total));
            var recent=totals.ToDictionary(x=>x.Key,x=>previous.Count==0?0:Math.Max(0,x.Value-previous.GetValueOrDefault(x.Key)));
            previous=totals;
            earth.Totals(totals,recent);
            var places=totals.OrderByDescending(x=>x.Value).Select(x=>new{Code=x.Key,Caption=(recent[x.Key]>0?"●  ":"")+(map.FirstOrDefault(l=>l.Code==x.Key)?.Name??x.Key)+"   "+Format(x.Value)}).ToArray();
            if(!list.IsMouseOver)list.ItemsSource=places;
            if(country=="" && places.Length!=0){country=places[0].Code;earth.FocusCountry(country);}
            if(!table.IsMouseOver && !table.IsKeyboardFocusWithin)Apps();
            info.Text=$"{totals.Count} направлений   ·   {Format(totals.Values.Sum())}   ·   {DateTime.Now:HH:mm:ss}";
        }
        list.SelectionChanged+=(_,_)=>{if(list.SelectedItem!=null && list.SelectedValue is string c)Pick(c);};
        list.SelectedValuePath="Code";
        var panel=new DockPanel();
        DockPanel.SetDock(earth,Dock.Left);
        Fill(panel,earth,Fill(new StackPanel(),info,Line(Act("Вращение / пауза",()=>earth.Rotate=!earth.Rotate)),list));
        async Task Rule(bool remove)
        {
            if(table.SelectedItem is not LocationApp app || string.IsNullOrWhiteSpace(app.Exe))throw new InvalidDataException("Выберите программу с известным путём.");
            if(!Confirm((remove?"Снять зарубежные ограничения БайтДозора для ":"Создать постоянные правила брандмауэра для всех известных зарубежных сетей, включая другие страны, для ")+app.Exe+"?"))return;
            await Task.Run(()=>{if(remove)AccessRules.Remove(app.Exe);else AccessRules.Apply(app.Exe,AccessRules.Plan(app.Exe));});
        }
        Page(Card("География интернета",panel,Hint("Перетащите Землю или нажмите на страну. Цвет указывает направление, толщина — объём. ● — обмен за последний интервал. "+(home==""?"Страна выхода неизвестна, линии скрыты.":"Условные линии от страны выхода "+home+", без трассировки."))),
            Card("Программы страны",selected,table,Line(Btn("Ограничить весь зарубежный трафик",()=>Rule(false)),Btn("Снять ограничение",()=>Rule(true)))));
        bool reading=false;long next=Environment.TickCount64+6000;
        async void Tick()
        {
            if(!IsLoaded || reading || Environment.TickCount64<next)return;
            next=Environment.TickCount64+6000;reading=true;
            try
            {
                var today=DateOnly.FromDateTime(DateTime.Now);
                var fresh=await Task.Run(()=>paths.Store.Snapshot(today,today,false));
                await Dispatcher.InvokeAsync(()=>{
                    if(!stop.IsCancellationRequested && tab==11){if(day!=today){previous.Clear();day=today;}current=fresh;Update();}
                });
            }
            catch(Exception ex){await Dispatcher.InvokeAsync(()=>{if(!stop.IsCancellationRequested)Status.Text=ex.Message;});}
            finally{reading=false;}
        }
        Update();refreshers.Add((11,Tick));
    }
}
