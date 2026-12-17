using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ByteDozor.Windows;

internal sealed class OwlCompanion:Window
{
    private readonly TextBlock note=new(){Foreground=Brushes.White,FontSize=13,TextWrapping=TextWrapping.Wrap,MaxWidth=206};
    private readonly Border bubble;
    internal OwlCompanion(Visual face,Action tips)
    {
        ShowInTaskbar=false;ShowActivated=false;WindowStyle=WindowStyle.None;AllowsTransparency=true;
        Background=Brushes.Transparent;Topmost=true;ResizeMode=ResizeMode.NoResize;SizeToContent=SizeToContent.WidthAndHeight;
        var panel=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right};
        bubble=new Border{Background=new SolidColorBrush(Color.FromArgb(239,14,36,65)),CornerRadius=new CornerRadius(16,16,3,16),
            BorderBrush=Brushes.Teal,BorderThickness=new Thickness(1),Padding=new Thickness(13,9,13,9),Child=note};
        var avatar=new Rectangle{Width=100,Height=100,Fill=new VisualBrush(face){Stretch=Stretch.Uniform},HorizontalAlignment=HorizontalAlignment.Right,Cursor=Cursors.Hand};
        panel.Children.Add(bubble);panel.Children.Add(avatar);
        Content=panel;
        Loaded+=(_,_)=>{Left=SystemParameters.WorkArea.Right-270;Top=SystemParameters.WorkArea.Bottom-215;};
        MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)tips();else if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
        MouseRightButtonUp+=(_,_)=>bubble.Visibility=bubble.IsVisible?Visibility.Collapsed:Visibility.Visible;
        ToolTip="Двойной щелчок · рекомендации. Правая кнопка · подсказка.";
    }
    internal void ShowTip(string text)=>note.Text=text;
}
public partial class MainWindow
{
    private OwlCompanion? companion;
    private long blinkAt,badgeUntil;
    private bool full;
    private WindowState beforeFull;
    private WindowStyle beforeStyle;
    private double widthLimit,heightLimit;
    private readonly RotateTransform turnHead=new();
    private void DisplaySetup()
    {
        OwlFace.RenderTransform=turnHead;
        MouseMove+=(_,e)=>{
            if(!SystemParameters.ClientAreaAnimation)return;
            var p=e.GetPosition(OwlFace);
            turnHead.Angle=Math.Clamp((p.X-50)*.04,-8,8);
        };
        MouseLeave+=(_,_)=>turnHead.Angle=0;
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.F11 || full && e.Key==Key.Escape)
            {
                e.Handled=true;if(e.IsRepeat)return;
                if(!full)
                {
                    beforeFull=WindowState;beforeStyle=WindowStyle;widthLimit=MaxWidth;heightLimit=MaxHeight;
                    WindowState=WindowState.Normal;WindowStyle=WindowStyle.None;MaxWidth=MaxHeight=double.PositiveInfinity;WindowState=WindowState.Maximized;
                }
                else
                {
                    WindowState=WindowState.Normal;WindowStyle=beforeStyle;MaxWidth=widthLimit;MaxHeight=heightLimit;WindowState=beforeFull;
                }
                full=!full;
            }
        };
    }
    private void DisplayMode()
    {
        Opacity=settings.Plus.Transparent?.94:1;
        if(!settings.Plus.Pet || settings.PrivateScreen || closing.IsCancellationRequested)
        {
            companion?.Close();companion=null;
        }
        else if(companion==null)
        {
            companion=new(OwlFace,()=>{Restore();OpenCenter();});
            companion.Closed+=(_,_)=>companion=null;
            companion.Show();
        }
    }
    private int ThemeIndex()=>settings.Plus.DailyTheme?(DateTime.Now.Hour is >=7 and <20?2:0):settings.Theme;
    private void MoodUpdate(long blocked,bool offline,bool asleep,bool high,bool warning,bool threat,ScaleTransform transform)
    {
        var now=Environment.TickCount64;
        if(prevBlocked>=0 && blocked>prevBlocked)badgeUntil=now+3500;
        GuardBadge.Visibility=now<badgeUntil || threat?Visibility.Visible:Visibility.Collapsed;
        Headphones.Visibility=game.Active!=null?Visibility.Visible:Visibility.Collapsed;
        if(!threat && !warning && !offline && settings.Plus.OwlStyle!=0)
            EyeL.Fill=EyeR.Fill=settings.Plus.OwlStyle==1?Brushes.DeepSkyBlue:Brushes.Gold;
        if(now>=blinkAt && SystemParameters.ClientAreaAnimation && !asleep)
        {
            blinkAt=now+Random.Shared.Next(5500,14500);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1,.07,TimeSpan.FromMilliseconds(105)){AutoReverse=true,FillBehavior=FillBehavior.Stop});
        }
        companion?.ShowTip(offline?"Проверьте соединение с роутером.":threat?"Обнаружена угроза. Проверьте журнал Щита.":warning?"Лимит исчерпан. Откройте «Экономию».":asleep?"Тихая ночь. Дозор продолжается.":game.Active!=null?"Игровой режим · Ctrl+Shift+F9 переключает виджет.":high?"Идёт активная передача. Проверьте фоновые приложения.":$"Сегодня {BytesConverter.Format(byteToday)} · Щит остановил {blocked:N0} запросов.");
    }
}
