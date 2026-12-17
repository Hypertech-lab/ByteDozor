using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Drawing=System.Drawing;

namespace ByteDozor.Windows;

internal partial class CenterWindow
{
    private void Appearance(StackPanel page)
    {
        var theme=Choice(["Тёмная","AMOLED","Светлая"],prefs.Theme,130);
        var accent=Choice(["Мята","Голубой","Сирень","Янтарь","Роза"],Options.Accent,135);
        var language=Choice(["Русский","English (beta)"],Options.English?1:0,145);
        var scale=Choice(["85%","90%","95%","100%","105%","110%","115%"],(int)Math.Round((Options.UiScale-1)*20)+3,98);
        var automatic=Flag("Светлая тема с 07:00 до 20:00",Options.DailyTheme);
        var transparent=Flag("Полупрозрачное главное окно",Options.Transparent);
        var pet=Flag("Показывать сову на рабочем столе",Options.Pet);
        var style=Choice(["Классика","Лёд","Янтарь"],Options.OwlStyle,140);
        var graph=Flag("График FPS и пинга",Options.GraphWidget);
        var details=Flag("Подробный виджет",Options.WidgetDetails);
        var compact=Flag("Компактная главная страница",Options.Compact);
        var mini=Flag("Мини-график приёма и передачи вместо значка в трее",Options.MiniGraph);
        page.Children.Insert(0,Card("Внешний вид",Line(Hint("Тема"),theme,Hint("Акцент"),accent,Hint("Язык"),language),
            Line(Hint("Масштаб главной страницы"),scale),Line(compact,transparent),automatic,Line(pet,style),mini,Line(graph,details),Hint("F11 · полный экран. Esc · выход. "+"Перетаскивайте карточки трафика мышью. Нажмите на сову, чтобы открыть рекомендации."),
            Line(Act("Применить",()=>{
                Options.Pet=pet.IsChecked==true;Options.OwlStyle=style.SelectedIndex;Options.Transparent=transparent.IsChecked==true;
                Options.DailyTheme=automatic.IsChecked==true;Options.GraphWidget=graph.IsChecked==true;Options.WidgetDetails=details.IsChecked==true;
                prefs.Theme=theme.SelectedIndex;Options.Accent=accent.SelectedIndex;Options.UiScale=.85+scale.SelectedIndex*.05;
                Options.Compact=compact.IsChecked==true;Options.MiniGraph=mini.IsChecked==true;Options.English=language.SelectedIndex==1;
                Save();Labels.Apply(this,Options.English);
            },true),Act("Вернуть порядок карточек",()=>{Options.Order=[];Save();}))));
    }
}
public partial class MainWindow
{
    private readonly Queue<(long Down,long Up)> miniSamples=new();
    private Drawing.Icon? miniIcon;
    [DllImport("user32.dll")]private static extern bool DestroyIcon(IntPtr handle);
    private void DrawMini(MonitorState? state)
    {
        if(!settings.Plus.MiniGraph || state==null)
        {
            if(miniIcon!=null){tray.Icon=trayIcon;miniIcon.Dispose();miniIcon=null;miniSamples.Clear();}
            return;
        }
        miniSamples.Enqueue((state.Down,state.Up));if(miniSamples.Count>16)miniSamples.Dequeue();
        double max=Math.Max(1024,miniSamples.Max(x=>Math.Max(x.Down,x.Up)));
        using var bitmap=new Drawing.Bitmap(32,32);
        using(var graphics=Drawing.Graphics.FromImage(bitmap))
        {
            graphics.Clear(Drawing.Color.FromArgb(7,22,42));
            using var receive=new Drawing.Pen(Drawing.Color.Turquoise,2);
            using var send=new Drawing.Pen(Drawing.Color.Orange,2);
            int x=33-2*miniSamples.Count;
            foreach(var (down,up) in miniSamples)
            {
                graphics.DrawLine(receive,x,15,x,(int)(14-14*down/max));
                graphics.DrawLine(send,x,17,x,(int)(18+13*up/max));x+=2;
            }
        }
        var h=bitmap.GetHicon();
        try
        {
            using var borrowed=Drawing.Icon.FromHandle(h);
            var icon=(Drawing.Icon)borrowed.Clone();
            tray.Icon=icon;miniIcon?.Dispose();miniIcon=icon;
        }
        finally{DestroyIcon(h);}
    }
    private void Earth_Click(object sender,RoutedEventArgs e)=>OpenCenter(11);
    private void Owl_Click(object sender,MouseButtonEventArgs e)=>OpenCenter(0);
    private void InitLook()
    {
        DisplaySetup();
        var eyes=new TranslateTransform();Pupils.RenderTransform=eyes;
        MouseMove+=(_,e)=>{
            var p=e.GetPosition(Eyes);
            eyes.X=Math.Clamp((p.X-50)/110,-4,4);eyes.Y=Math.Clamp((p.Y-44)/120,-2,3);
        };
        MouseLeave+=(_,_)=>eyes.X=eyes.Y=0;
        foreach(Border card in Metrics.Children)
        {
            card.Cursor=Cursors.SizeAll;
            card.MouseLeftButtonDown+=(_,e)=>{card.CaptureMouse();card.Opacity=.65;e.Handled=true;};
            card.LostMouseCapture+=(_,_)=>card.Opacity=1;
            card.MouseLeftButtonUp+=(_,e)=>{
                if(!card.IsMouseCaptured)return;
                card.ReleaseMouseCapture();
                var pos=e.GetPosition(Metrics);
                if(pos.Y<0 || pos.Y>Metrics.ActualHeight || Metrics.ActualWidth<=0 || pos.X<0 || pos.X>=Metrics.ActualWidth)return;
                var target=(int)(pos.X/Metrics.ActualWidth*5);
                var other=Metrics.Children.Cast<Border>().FirstOrDefault(x=>Grid.GetColumn(x)==target);
                if(other==null || other==card)return;
                Grid.SetColumn(other,Grid.GetColumn(card));Grid.SetColumn(card,target);
                settings.Plus.Order=Metrics.Children.Cast<Border>().Select(Grid.GetColumn).ToArray();
                ApplyOrder();
                try{Paths.Write(paths.Settings,settings);}catch(Exception ex){Error("Карточки",ex);}
            };
        }
        Dashboard.SizeChanged+=(_,_)=>ScaleDashboard();
        ApplyLook();
    }
    private void ApplyOrder()
    {
        var order=settings.Plus.Order;
        if(!order.Order().SequenceEqual(Enumerable.Range(0,5)))order=[0,1,2,3,4];
        for(int i=0;i<5;i++)
        {
            var card=(Border)Metrics.Children[i];Grid.SetColumn(card,order[i]);
            card.Margin=new Thickness(0,0,order[i]==4?0:10,0);
        }
    }
    private void ScaleDashboard()
    {
        double scale=Math.Clamp(settings.Plus.UiScale,.85,1.15);
        if(ActualWidth>0)scale=Math.Min(scale,Math.Max(.85,(ActualWidth-40)/1050));
        if(Dashboard.LayoutTransform is not ScaleTransform s || Math.Abs(s.ScaleX-scale)>.001)Dashboard.LayoutTransform=new ScaleTransform(scale,scale);
    }
    private void ApplyLook()
    {
        Palette.Accent=settings.Plus.Accent;Palette.Use(ThemeIndex());DisplayMode();
        Summary.Visibility=settings.Plus.Compact?Visibility.Collapsed:Visibility.Visible;
        ScaleDashboard();AdaptSpacing();ApplyOrder();
        Labels.English=settings.Plus.English;
        Labels.Apply(this,settings.Plus.English);
    }
}
