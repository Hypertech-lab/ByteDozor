using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Diagnostics.Tracing.Session;
using Microsoft.Diagnostics.Tracing;

namespace ByteDozor.Windows;

internal sealed record PlayProfile(bool Priority,bool Quiet,bool Overlay,string Background,bool Stream=false,bool TestPing=false);
internal sealed class PlayStats : IDisposable
{
    private readonly ResourceSampler usage=new(false);
    private readonly RunningApp app;
    private readonly DateTime start=DateTime.Now;
    private readonly List<double> history=[];
    private readonly long since=Environment.TickCount64;
    private long last;
    private double cpu=-1,gpu=-1;
    private int frames;
    private TraceEventSession? trace;
    private bool reading,disposed;
    internal double? Fps {get;private set;}
    internal string Text {get;private set;}="FPS —   CPU —   GPU —";
    internal PlayStats(RunningApp running)
    {
        app=running;
        last=since;
        try
        {
            var provider=new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
            var session=trace=new TraceEventSession("ByteDozor-Present-"+Environment.ProcessId){StopOnDispose=true};
            session.EnableProvider(provider,TraceEventLevel.Verbose,ulong.MaxValue,new TraceEventProviderOptions{ProcessIDFilter=[app.Id]});
            var source=session.Source;
            source.Dynamic.All+=e=>{if(e.ProcessID==app.Id && e.ProviderGuid==provider && (int)e.ID==42)Interlocked.Increment(ref frames);};
            _=Task.Factory.StartNew(()=>{try{source.Process();}catch(Exception){}},TaskCreationOptions.LongRunning);
        }
        catch(Exception){try{trace?.Dispose();}catch(Exception){}trace=null;}
    }
    internal async void Tick()
    {
        if(reading || disposed)return;
        reading=true;
        try
        {
            var item=await Task.Run(()=>usage.Read().FirstOrDefault(x=>x.Pid==app.Id));
            if(disposed)return;
            var now=Environment.TickCount64;
            if(now-last<900)return;
            var n=Interlocked.Exchange(ref frames,0);
            double fps=n*1000d/(now-last);
            last=now;
            if(n>0 || history.Count>0)
            {
                history.Add(Math.Round(fps,1));
                if(history.Count>18000)history.RemoveRange(0,3000);
            }
            if(item!=null)
            {
                if(double.TryParse(item.Cpu.TrimEnd('%'),out var c))cpu=Math.Max(cpu,c);
                if(double.TryParse(item.Gpu.TrimEnd('%'),out var g))gpu=Math.Max(gpu,g);
            }
            Fps=history.Count==0?null:fps;
            Text="FPS "+(history.Count==0?"—":fps.ToString("N0"))+"    CPU "+(item?.Cpu??"—")+"    GPU "+(item?.Gpu??"—");
        }
        catch(Exception){Text="Показатели игры недоступны";}
        finally{reading=false;}
    }
    internal SessionInfo Finish()=>new(start,app.Name,(int)((Environment.TickCount64-since)/1000),history.ToArray(),cpu,gpu);
    public void Dispose()
    {
        disposed=true;
        try{trace?.Dispose();}catch(Exception){}
        usage.Dispose();
    }
}
public partial class MainWindow
{
    private PlayStats? playStats;
    private HwndSource? hotWindow;
    private const int overlayKey=0x42F9;
    [DllImport("user32.dll")]private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    private IntPtr HotMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
    {
        if(message==0x312 && (int)w==overlayKey && game.Active!=null)
        {
            handled=true;
            game.Overlay=true;ToggleWidget();
        }
        return IntPtr.Zero;
    }
    private void PlayPulse()
    {
        if(game.Active==null || game.Busy || finishing)return;
        if(playStats==null)
        {
            playStats=new(game.Active);
            var hwnd=new WindowInteropHelper(this).Handle;
            if(RegisterHotKey(hwnd,overlayKey,0x4006,0x78))
            {
                hotWindow=HwndSource.FromHwnd(hwnd);hotWindow?.AddHook(HotMessage);
            }
            else desk.Note("Игры","Ctrl+Shift+F9 занято","Управляйте виджетом из трея.");
        }
        ProPulse();playStats.Tick();
    }
    private void StopStats()
    {
        if(hotWindow!=null){UnregisterHotKey(hotWindow.Handle,overlayKey);hotWindow.RemoveHook(HotMessage);hotWindow=null;}
        if(playStats==null)return;
        var info=playStats.Finish();
        playStats.Dispose();playStats=null;gamePing=null;nextProbe=0;widget?.ResetGraph();
        if(!settings.PrivateScreen)
        {
            desk.Sessions.Insert(0,info);desk.Sessions=desk.Sessions.Take(40).ToList();
            desk.Note("Игры",info.Name,"Сессия завершена · "+info.Duration);
        }
    }
}
internal partial class CenterWindow
{
    private string loadedProfile="";
    private void SaveProfile()
    {
        var path=game.Active?.Path??Suggestion()?.Path??custom;
        if(path=="")return;
        var key=path.ToUpperInvariant();
        var profile=new PlayProfile(Options.Priority,Options.Quiet,Options.Overlay,background,streamGame.IsChecked==true,pingGame.IsChecked==true);
        if(autoGame.IsChecked==true)
        {
            if(!Confirm($"Автоматически запускать профиль при обнаружении {path}?"+
                (profile.Priority?"\nБудет применено временное правило QoS.":"")+
                (background!=""?"\nБрандмауэр временно ограничит интернет для "+background:"")+
                (profile.TestPing?"\nВключить запросы к yandex.ru каждую минуту во время игры?":"")))throw new OperationCanceledException("Автозапуск профиля не сохранён.");
            Options.AutoPlay.Add(key);
        }
        else Options.AutoPlay.Remove(key);
        Options.Games[key]=profile;
    }
    private void PlayerTools(StackPanel page)
    {
        var grid=Table(172,("Начало","Time",1.1),("Игра","Name",1.5),("Длительность","Duration",1.2),("FPS ср. / мин.","Fps",1.1),("Пик CPU / GPU","Load",1.4));
        grid.SelectionMode=DataGridSelectionMode.Extended;
        var compare=Hint(CompareGames([]));
        var plot=new Canvas{Width=680,Height=95,Background=Brushes.Transparent};
        var msg=Hint();var label=Hint();var saved=Hint();
        grid.SelectionChanged+=(_,_)=>{
            compare.Text=CompareGames(grid.SelectedItems.OfType<SessionInfo>().ToArray());
            plot.Children.Clear();label.Text="";
            if(grid.SelectedItem is not SessionInfo s || s.Frames.Length==0){label.Text="Нет доступных событий DXGI.";return;}
            double max=Math.Max(1,s.Frames.Max());
            var curve=new System.Windows.Shapes.Polyline{StrokeThickness=2};
            curve.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Mint");
            for(int i=0;i<s.Frames.Length;i++)curve.Points.Add(new(4+i*672d/Math.Max(1,s.Frames.Length-1),90-85*s.Frames[i]/max));
            plot.Children.Add(curve);
            label.Text=$"Максимум {max:N0} FPS   ·   минимум {s.Frames.Min():N0} FPS   ·   {s.Frames.Length} замеров";
        };
        page.Children.Insert(0,Card("Профиль игры",saved,msg,autoGame,streamGame,pingGame,Hint("Температуры доступны при наличии локальных датчиков LibreHardwareMonitor или OpenHardwareMonitor. Бирюзовая линия — FPS, оранжевая — последний пинг. "+"Ctrl+Shift+F9 переключает оверлей во время игры. FPS оценивается по вызовам Present в DXGI. Прочерк означает отсутствие данных. Пинг берётся из проверок связи.")));
        page.Children.Add(Card("История сессий",grid,compare,label,new Viewbox{Child=plot,Stretch=Stretch.Uniform,MaxHeight=104}));
        SessionInfo? head=null;
        refreshers.Add((4,()=>{
            var path=(game.Active?.Path??Suggestion()?.Path??custom).ToUpperInvariant();
            if(loadedProfile!=path)
            {
                loadedProfile=path;
                var p=Options.Games.GetValueOrDefault(path)??new PlayProfile(Options.Priority,Options.Quiet,Options.Overlay,Options.Background);
                autoGame.IsChecked=Options.AutoPlay.Contains(path);streamGame.IsChecked=p.Stream;pingGame.IsChecked=p.TestPing;
                Priority.IsChecked=p.Priority;Quiet.IsChecked=p.Quiet;Overlay.IsChecked=p.Overlay;background=p.Background;
            }
            saved.Text=path==""?"Выберите игру или запустите её. Настройки можно сохранить отдельно для каждой игры.":Path.GetFileName(path)+"   ·   "+(Options.Games.ContainsKey(path)?"сохранённый профиль":"новый профиль");
            msg.Text=GameStats();
            if(!prefs.PrivateScreen && head!=desk.Sessions.FirstOrDefault()){head=desk.Sessions.FirstOrDefault();grid.ItemsSource=desk.Sessions.ToArray();grid.SelectedIndex=0;}
        }));
    }
}
