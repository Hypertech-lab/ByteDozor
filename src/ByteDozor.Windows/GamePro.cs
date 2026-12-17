using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal static class Temperatures
{
    internal static string Read()
    {
        double cpu=-1,gpu=-1;
        foreach(var provider in new[]{"LibreHardwareMonitor","OpenHardwareMonitor"})
        {
            try
            {
                dynamic locator=Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator",true)!)!;
                dynamic service=locator.ConnectServer(".", 
                    @"root\"+provider);
                foreach(dynamic sensor in service.ExecQuery("SELECT Identifier,Value FROM Sensor WHERE SensorType='Temperature'"))
                {
                    var id=((string)sensor.Identifier).ToLowerInvariant();
                    double c=Convert.ToDouble(sensor.Value);
                    if(c is <1 or >140)continue;
                    if(id.Contains("cpu"))cpu=Math.Max(cpu,c);
                    if(id.Contains("gpu"))gpu=Math.Max(gpu,c);
                }
                if(cpu>=0 || gpu>=0)break;
            }
            catch(Exception){}
        }
        string Value(double v)=>v<0?"—":$"{v:N0}°C";
        return "CPU "+Value(cpu)+"    GPU "+Value(gpu);
    }
}
internal sealed class GameGraph:Canvas
{
    private readonly Queue<(double? Frames,long? Ping)> points=new();
    internal GameGraph(){Width=250;Height=44;Margin=new Thickness(0,7,0,0);ClipToBounds=true;}
    internal void Add(double? fps,long? ping)
    {
        points.Enqueue((fps,ping));if(points.Count>60)points.Dequeue();
        Children.Clear();
        void Curve(double?[] values,Brush color)
        {
            var max=Math.Max(60,values.Max()??0);
            Polyline? line=null;
            for(int i=0;i<values.Length;i++)
            {
                if(values[i] is not double value){line=null;continue;}
                if(line==null){line=new Polyline{Stroke=color,StrokeThickness=2};Children.Add(line);}
                line.Points.Add(new((60-values.Length+i)*Width/60,Height-2-value*(Height-5)/max));
            }
        }
        Curve(points.Select(x=>x.Frames).ToArray(),Brushes.Turquoise);
        Curve(points.Select(x=>(double?)x.Ping).ToArray(),Brushes.Orange);
    }
    internal void Clear(){points.Clear();Children.Clear();}
}
public partial class MainWindow
{
    private long nextProbe,nextTemp;
    private string temperature="";
    private bool tempBusy;
    private LinkSample? gamePing;
    private PlayProfile? ActiveProfile=>game.Active is {} a?settings.Plus.Games.GetValueOrDefault(a.Path.ToUpperInvariant()):null;
    private async Task StartAutomatically(RunningApp app,PlayProfile profile)
    {
        try
        {
            var options=new PlusSettings{Background=profile.Background,Overlay=profile.Overlay,Quiet=profile.Quiet || profile.Stream,Priority=profile.Priority};
            await game.Start(app,options);
            if(!settings.PrivateScreen)desk.Note("Игры",profile.Stream?"Стриминг включён":"Автоматический игровой режим",app.Name);
        }
        catch(Exception ex){Tip("Игровой режим",ex.GetBaseException().Message);}
    }
    private async void ReadTemperatures()
    {
        tempBusy=true;
        try{temperature=await Task.Run(Temperatures.Read);nextTemp=Environment.TickCount64+(temperature.Contains("°")?10000:90000);}
        finally{tempBusy=false;}
    }
    private void ProPulse()
    {
        var now=Environment.TickCount64;
        if(!tempBusy && now>=nextTemp)ReadTemperatures();
        if(ActiveProfile?.TestPing==true && collecting && now>=nextProbe && !connections.Quality.Busy)
        {
            nextProbe=now+60000;
            _=connections.Quality.Run(token:closing.Token);
        }
        var sample=connections.Quality.Latest;
        if(sample!=null && sample!=gamePing && DateTimeOffset.Now-sample.At<TimeSpan.FromMinutes(1))
        {
            gamePing=sample;
            if(sample.PingMs>=150 || sample.Replies is >0 and <4 || !Insights.Success(sample))
            {
                desk.Note("Игры","Нестабильное соединение",sample.State+" · "+sample.Delay);
                if(!game.Quiet)tray.ShowBalloonTip(4000,"Нестабильное соединение",sample.Delay,System.Windows.Forms.ToolTipIcon.Warning);
            }
        }
    }
    private string PlayCaption()=>playStats==null?"":(ActiveProfile?.Stream==true?"● СТРИМ    ":"")+playStats.Text+
        (string.IsNullOrEmpty(temperature)?"":"\n"+temperature)+(gamePing is {} p && DateTimeOffset.Now-p.At<TimeSpan.FromMinutes(2) && (p.PingMs>=150 || !Insights.Success(p))?"\n⚠ Проверьте соединение":"");
}
internal partial class CenterWindow
{
    private readonly CheckBox autoGame=Flag("Автоматически включать сохранённый профиль при обнаружении",false);
    private readonly CheckBox streamGame=Flag("Стриминг · скрыть обычные уведомления и показывать скорость отдачи",false);
    private readonly CheckBox pingGame=Flag("Проверять связь с yandex.ru раз в минуту во время игры",false);
    private static string CompareGames(SessionInfo[] items)
    {
        if(items.Length<2)return "Выберите две сессии с зажатой клавишей Ctrl для сравнения.";
        var sorted=items.OrderBy(x=>x.Start).ToArray();
        var a=sorted.First();var b=sorted.Last();
        string fps=a.Frames.Length==0 || b.Frames.Length==0?"—":(b.Frames.Average()-a.Frames.Average()).ToString("+0.0;-0.0;0");
        return $"Сравнение · {a.Name} → {b.Name}    ·    разница среднего FPS {fps}    ·    длительность {a.Duration} → {b.Duration}";
    }
}
