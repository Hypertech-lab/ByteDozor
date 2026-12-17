using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ByteDozor.Core;
using Microsoft.Win32;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal partial class CenterWindow
{
    internal Func<DateOnly,DateOnly,TrafficRow[]>? MonthSource;
    private TrafficRow[]? monthHistory;
    private DateOnly historyDay=DateOnly.FromDateTime(DateTime.Today),month;
    private DateTime lastRead=DateTime.Now;
    private bool monthReading;
    private long monthAds;
    private string? region;
    private readonly List<(WatchWindow.Land Land,System.Windows.Shapes.Path Shape)> countries=new();
    internal TrafficRow[] MonthSelection {get;private set;}=[];

    private DateOnly ChosenMonth=>new DateOnly(historyDay.Year,historyDay.Month,1).AddMonths(Month.SelectedIndex==1?-1:0);
    private string? CountryName=>region==null?null:countries.First(x=>x.Land.Code==region).Land.Name;

    private async void RefreshMonth()
    {
        if(month!=ChosenMonth)DrawMonth();
        var today=DateOnly.FromDateTime(DateTime.Today);
        if(!IsLoaded || monthReading || MonthSource is not {} source || (Month.SelectedIndex==1 && today==historyDay))return;
        monthReading=true;
        TrafficRow[] fresh;
        try
        {
            // A new day can close a month. Reload both periods to include the last samples before midnight.
            var since=today==historyDay?today:new DateOnly(today.Year,today.Month,1).AddMonths(-1);
            fresh=await Task.Run(()=>source(since,today));
        }
        catch(Exception)
        {
            if(!stop.IsCancellationRequested && Month.SelectedIndex==0)
                MonthStamp.Text=Labels.T("Не удалось обновить данные");
            return;
        }
        finally{monthReading=false;}
        if(!stop.IsCancellationRequested)ApplyMonthSnapshot(today,fresh);
    }

    internal void ApplyMonthSnapshot(DateOnly today,TrafficRow[] fresh)
    {
        var history=monthHistory??rows;
        bool rollover=today!=historyDay;
        historyDay=today;
        lastRead=DateTime.Now;
        if(rollover || !history.Where(r=>r.Day==today).SequenceEqual(fresh))
        {
            monthHistory=rollover?fresh:history.Where(r=>r.Day!=today).Concat(fresh).ToArray();
            if(rollover || Month.SelectedIndex==0)DrawMonth();
        }
        else if(Month.SelectedIndex==0)
        {
            if((shield?.Stats.Ads(month)??0)!=monthAds)DrawMonth();
            else ShowMonthTime();
        }
    }

    private void ShowMonthTime()=>MonthStamp.Text=month.ToString("MMMM yyyy",Labels.English?
        System.Globalization.CultureInfo.GetCultureInfo("en-US"):System.Globalization.CultureInfo.GetCultureInfo("ru-RU"))+
        (Month.SelectedIndex==0?"   ·   "+Labels.T("Обновлено")+" "+lastRead.ToString("HH:mm:ss"):"");

    private void MonthChanged(object sender,SelectionChangedEventArgs e){if(ready)RefreshMonth();}
    private void ClearRegion(object sender,RoutedEventArgs e)=>SelectRegion(null);
    internal void SelectRegion(string? code)
    {
        region=region==code?null:code;
        DrawMonth();
    }

    private void MonthLayoutChanged(object sender,SizeChangedEventArgs e)
    {
        if(!e.WidthChanged)return;
        var small=e.NewSize.Width<680;
        Grid.SetColumnSpan(MonthGeography,small?2:1);
        MonthGeography.Margin=small?new Thickness(0,0,0,14):new Thickness(0,0,20,0);
        Grid.SetColumn(MonthRanking,small?0:1);
        Grid.SetRow(MonthRanking,small?1:0);
        Grid.SetColumnSpan(MonthRanking,small?2:1);
        MonthStats.Rows=small?2:1;
        MonthStats.Columns=small?2:4;
        foreach(FrameworkElement row in MonthApps.Children)row.Height=RankHeight;
    }
    private double RankHeight=>Math.Clamp(MonthLayout.ActualWidth*.052,44,88);
    private Brush MonthBrush(string key)=>(Brush)FindResource(key);

    private void DrawMonth()
    {
        if(month!=ChosenMonth)region=null;
        month=ChosenMonth;
        monthAds=shield?.Stats.Ads(month)??0;
        var data=(monthHistory??rows).Where(r=>r.Day.Year==month.Year && r.Day.Month==month.Month && r.Zone!=TrafficZone.Local).ToArray();
        var totals=data.GroupBy(r=>r.Country).ToDictionary(g=>g.Key,g=>g.Sum(r=>r.Total));
        DrawCountries(totals);
        MonthSelection=region==null?data:data.Where(r=>r.Country==region).ToArray();
        var total=MonthSelection.Sum(r=>r.Total);
        MonthStats.Children.Clear();
        void Stat(string title,string value,string color)
        {
            var content=new StackPanel();
            content.Children.Add(new TextBlock{Text=Labels.T(title),Foreground=MonthBrush("Secondary"),FontSize=13});
            content.Children.Add(new TextBlock{Text=value,FontSize=21,FontWeight=FontWeights.SemiBold,Foreground=MonthBrush(color),Margin=new Thickness(0,4,0,0)});
            MonthStats.Children.Add(new Border{Child=content,CornerRadius=new CornerRadius(9),Background=MonthBrush("Night"),
                Padding=new Thickness(12,10,10,10),Margin=new Thickness(3)});
        }
        Stat("Всего за месяц",Format(total),"Primary");
        Stat("Зарубежный",Format(MonthSelection.Where(r=>r.Zone==TrafficZone.Foreign).Sum(r=>r.Total)),"Amber");
        Stat("Получено",Format(MonthSelection.Sum(r=>r.Received)),"Cyan");
        if(region==null)Stat("Реклама и прочее",$"≈ {monthAds:N0}","Mint");
        else Stat("Отправлено",Format(MonthSelection.Sum(r=>r.Sent)),"Mint");
        DrawRanking(total);
        ShowMonthTime();
    }

    private void DrawCountries(Dictionary<string,long> totals)
    {
        if(countries.Count==0)
        {
            foreach(var land in WatchWindow.atlas.Value.Where(l=>!l.Shape.IsEmpty()))
            {
                var path=new System.Windows.Shapes.Path{Data=land.Shape,Stroke=MonthBrush("Panel"),StrokeThickness=1};
                path.MouseLeftButtonUp+=(_,_)=>SelectRegion(land.Code);
                path.MouseEnter+=(_,_)=>path.Opacity=.72;
                path.MouseLeave+=(_,_)=>path.Opacity=1;
                ToolTipService.SetInitialShowDelay(path,100);
                countries.Add((land,path));
                MonthMap.Children.Add(path);
            }
        }
        var active=countries.Where(p=>totals.GetValueOrDefault(p.Land.Code)>0).Select(p=>p.Land.Code).ToHashSet();
        if(region!=null && !active.Contains(region))region=null;
        var peak=active.Select(code=>totals[code]).DefaultIfEmpty().Max();
        foreach(var (land,path) in countries)
        {
            var bytes=totals.GetValueOrDefault(land.Code);
            path.IsHitTestVisible=bytes>0;
            path.Cursor=Cursors.Hand;
            path.Fill=MonthBrush(bytes<=0?"Line":land.Code==region?"Amber":bytes==peak?"Mint":"Cyan");
            if(bytes>0)path.ToolTip=land.Name+"   ·   "+Format(bytes);
        }
        MonthRegion.Text=CountryName??Labels.T("Страны и направления")+"   ·   "+active.Count;
        MonthReset.Visibility=region==null?Visibility.Collapsed:Visibility.Visible;
        MonthHint.Text=Labels.T(active.Count==0?"Пока нет данных по странам":region==null?
            "Выберите страну на карте, чтобы увидеть её приложения":"Выбрана страна. Нажмите ещё раз, чтобы снять фильтр");
    }

    private void DrawRanking(long total)
    {
        var apps=TrafficStore.GroupApps(MonthSelection).OrderByDescending(a=>a.Total).Take(5).ToArray();
        MonthApps.Children.Clear();
        MonthShare.Text=total==0?"":(apps.Sum(a=>a.Total)/(double)total).ToString("P0")+" "+Labels.T("трафика");
        if(apps.Length==0)MonthApps.Children.Add(new TextBlock{Text=Labels.T("За этот месяц данных пока нет"),Foreground=MonthBrush("Secondary")});
        foreach(var app in apps)
        {
            var label=new DockPanel();
            var bytes=new TextBlock{Text=Format(app.Total),Foreground=MonthBrush("Secondary"),Margin=new Thickness(8,0,0,0)};
            DockPanel.SetDock(bytes,Dock.Right);
            label.Children.Add(bytes);
            label.Children.Add(new TextBlock{Text=app.App,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis});
            var track=new Grid{Height=6,Margin=new Thickness(0,7,0,0)};
            var ratio=app.Total/(double)Math.Max(1,apps[0].Total);
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(ratio,GridUnitType.Star)});
            track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1-ratio,GridUnitType.Star)});
            var rail=new Border{Background=MonthBrush("Line"),CornerRadius=new CornerRadius(3)};
            Grid.SetColumnSpan(rail,2);
            track.Children.Add(rail);
            track.Children.Add(new Border{Background=MonthBrush("Mint"),CornerRadius=new CornerRadius(3)});
            var row=new StackPanel{Height=RankHeight,Background=Brushes.Transparent,
                ToolTip=app.App+"   ·   ↓ "+Format(app.Received)+"   ↑ "+Format(app.Sent)};
            row.Children.Add(label);
            row.Children.Add(track);
            MonthApps.Children.Add(row);
        }
    }

    internal BitmapSource MonthImage()=>MonthlyPoster.Render(MonthSelection,month,monthAds,CountryName);
    private void Export_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var image=MonthImage();
            var suffix=region==null?"":"-"+region;
            var dialog=new SaveFileDialog{FileName=$"ByteDozor-{month:yyyy-MM}{suffix}.png",Filter="PNG (*.png)|*.png",DefaultExt=".png"};
            if(dialog.ShowDialog(this)!=true)return;
            MonthlyPoster.Save(dialog.FileName,image);
            Status.Text=Labels.T("Изображение сохранено")+"  "+dialog.FileName;
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }
}
