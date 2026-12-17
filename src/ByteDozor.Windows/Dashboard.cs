using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

public partial class MainWindow
{
    private Brush Amber=>(Brush)FindResource("Amber");
    private Brush Mint=>(Brush)FindResource("Mint");
    internal void ShowTaskbarBudget(Budget budget)
    {
        TaskbarItemInfo??=new TaskbarItemInfo();
        TaskbarItemInfo.ProgressValue=Math.Clamp(budget.Percent/100d,0,1);
        TaskbarItemInfo.ProgressState=WatchSummary.Status(budget) switch
        {
            Signal.Idle=>TaskbarItemProgressState.None,
            Signal.Warning=>TaskbarItemProgressState.Paused,
            Signal.Critical=>TaskbarItemProgressState.Error,
            _=>TaskbarItemProgressState.Normal
        };
    }
    private void DrawBudget(Budget b)
    {
        var until=WatchSummary.Until(b,DateTime.Now);
        var signal=WatchSummary.Status(b);
        Eyes.Visibility=signal==Signal.Idle?Visibility.Collapsed:Visibility.Visible;
        EyeL.Fill=EyeR.Fill=signal switch
        {
            Signal.Critical=>Brushes.Tomato,Signal.Warning=>Amber,_=>Mint
        };
        var caption=b.Limit<=0?"Лимит за месяц":b.Used>=b.Limit?"Лимит исчерпан":
            until!=null?$"Хватит до {until:dd.MM}":"Лимит за месяц";
        BudgetTitle.Text=caption;
        BudgetTitle.ToolTip=caption;
        CycleText.Text=$"{b.Start:dd.MM} — {b.End:dd.MM.yyyy}"+(settings.PricePerGb>0?$"   ·   {b.Used/1000000000m*settings.PricePerGb:N2} ₽":"");
        LimitText.Text=b.Limit==0 ? "Лимит не задан" : $"{Format(b.Used)} из {Format(b.Limit)}";
        LimitText.ToolTip=LimitText.Text;
        LimitBar.Value=Math.Min(100,b.Percent);
        LimitBar.Foreground=signal==Signal.Critical?Brushes.Tomato:signal==Signal.Warning?Amber:Mint;
        ForecastText.Text=b.Limit==0?$"Зарубежный за период · {Format(b.Used)}":
            $"{b.Percent:N1}%   ·   Прогноз {Format((long)Math.Min(b.Forecast,9e18))}";
        ForecastText.ToolTip="Прогноз по средней скорости расхода с начала расчётного периода. Пропуски в истории снижают оценку.";
    }
    private void DrawChart(TrafficRow[] rows,int period,DateOnly today,DateOnly? since)
    {
        var foreign=rows.Where(r=>r.Zone==TrafficZone.Foreign).ToArray();
        bool hours=since==today;
        var first=since??rows.Select(r=>r.Day).DefaultIfEmpty(today).Min();
        displayed=new(first,today);
        ReportButton.IsEnabled=true;
        int days=today.DayNumber-first.DayNumber+1;
        int step=(days+39)/40;
        long[] values=new long[hours?24:(days+step-1)/step];
        foreach(var r in foreign)
        {
            var index=hours?r.Hour:(r.Day.DayNumber-first.DayNumber)/step;
            if(index>=0 && index<values.Length) values[index]+=r.Total;
        }
        Bars.Children.Clear();
        var max=Math.Max(values.Max(),1);
        ChartTitle.Text=hours?"Зарубежный по часам":step==1?"Зарубежный по дням":$"Зарубежный за интервалы по {step} дн.";
        ChartStart.Text=hours?$"{today:dd.MM.yyyy}    00:00":first.ToString("dd.MM.yyyy");
        ChartEnd.Text=hours?"23:59":today.ToString("dd.MM.yyyy");
        if(hours && foreign.Any(r=>r.Hour<0)) ChartStart.Text+="   ·   История без времени не показана";
        if(values.All(n=>n==0)) {Bars.Children.Add(new TextBlock{Text="Нет данных за выбранный период",HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=(Brush)FindResource("Secondary")});return;}
        var fill=(Brush)FindResource("ChartFill");
        for(int i=0;i<values.Length;i++)
        {
            int j=i;
            var day=first.AddDays(hours?0:i*step);
            var end=DateOnly.FromDayNumber(Math.Min(day.DayNumber+step-1,today.DayNumber));
            var label=hours?$"{j:00}:00":step==1?$"{day:dd.MM}":$"{day:dd.MM} — {end:dd.MM}";
            var bar=new Border{Background=fill,VerticalAlignment=VerticalAlignment.Bottom,Height=Math.Max(2,76d*values[i]/max),
                CornerRadius=new CornerRadius(3,3,0,0),Opacity=values[i]>0?1:.25,Margin=new Thickness(2,0,2,0)};
            var slice=new TimeSlice(day,end,hours?i:-1);
            var button=new Button{Content=bar,Margin=new Thickness(0),Padding=new Thickness(0),
                Style=(Style)FindResource("ChartPoint"),IsEnabled=values[i]>0,
                ToolTip=$"{label}  ·  {Format(values[i])}   ·   Разобрать расход"};
            System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip.ToString());
            button.Click+=(_,_)=>OpenReport(slice);
            Bars.Children.Add(button);
        }
    }
    private TimeSlice? displayed;
    private bool loadingReport;
    private TimeSlice? customDates;
    private int previousPeriod=2;
    private bool pickingDates;
    private void PeriodChanged(object sender,SelectionChangedEventArgs e)
    {
        if(pickingDates || sender is not ComboBox box || box.SelectedIndex<0)return;
        if(box.SelectedIndex==9)
        {
            pickingDates=true;
            box.SelectedIndex=previousPeriod;
            box.IsDropDownOpen=false;
            Dispatcher.InvokeAsync(()=>
            {
                try
                {
                    if(!IsVisible || closing.IsCancellationRequested)return;
                    var today=DateOnly.FromDateTime(DateTime.Today);
                    var picker=new PeriodWindow(today,customDates??new(today.AddDays(-6),today)){Owner=this};
                    if(picker.ShowDialog()!=true)return;
                    var dates=picker.Period;
                    customDates=dates;
                    CustomPeriod.Content=dates.From==dates.To ? dates.Label :
                        dates.From.Year==dates.To.Year ? $"{dates.From:dd.MM} – {dates.To:dd.MM.yy}" : $"{dates.From:dd.MM.yy} – {dates.To:dd.MM.yy}";
                    CustomPeriod.ToolTip=dates.Label;
                    CustomPeriod.Visibility=Visibility.Visible;
                    previousPeriod=box.SelectedIndex=10;
                    Filters_Changed(sender,e);
                }
                finally{pickingDates=false;}
            });
            return;
        }
        previousPeriod=box.SelectedIndex;
        Filters_Changed(sender,e);
    }
    internal static (DateOnly? Start,DateOnly End) RangeFor(int period,DateOnly today,DateOnly cycle,TimeSlice? custom=null)
    {
        var month=new DateOnly(today.Year,today.Month,1);
        var monday=today.AddDays(-(((int)today.DayOfWeek+6)%7));
        return period switch
        {
            0=>(today,today),1=>(today.AddDays(-6),today),2=>(month,today),
            4=>(today.AddDays(-1),today.AddDays(-1)),5=>(today.AddDays(-29),today),
            6=>(month.AddMonths(-1),month.AddDays(-1)),7=>(cycle,today),
            8=>(monday.AddDays(-7),monday.AddDays(-1)),
            10 when custom is {} dates=>(dates.From,dates.To),_=>(null,today)
        };
    }
    private void Report_Click(object sender,RoutedEventArgs e)
    {
        if(displayed is {} range) OpenReport(range);
    }
    internal void OpenReportFor(string name,string exe)
    {
        if(displayed is {} range) OpenReport(range,name,exe);
    }
    private async void OpenReport(TimeSlice range,string? name=null,string? exe=null)
    {
        if(!ready || loadingReport) return;
        loadingReport=true;
        try
        {
            var now=DateTime.Now;
            var today=DateOnly.FromDateTime(now);
            var prefs=settings;
            var cycle=Budget.PeriodStart(today,prefs.StartDay);
            var data=await Task.Run(()=>
            {
                var rows=paths.Store.Snapshot(range.Previous.From,range.To,range.Hour>=0);
                if(name!=null) rows=rows.Where(r=>r.App.Equals(name,StringComparison.OrdinalIgnoreCase)
                    && r.Exe.Equals(exe,StringComparison.OrdinalIgnoreCase)).ToArray();
                var usage=TrafficStore.GroupApps(paths.Store.Snapshot(cycle,today,false));
                var budget=Budget.Calculate(now,prefs.StartDay,usage.Sum(a=>a.Foreign),prefs.Limit);
                return (analysis:TrafficAnalysis.Create(rows,range),usage,budget);
            });
            if(closing.IsCancellationRequested || !IsVisible) return;
            var dialog=new ReportWindow(data.analysis,data.usage,data.budget,today,name){Owner=this};
            if(dialog.ShowDialog()==true) Configure(dialog.ConfigurePath);
        }
        catch(Exception ex){Error("Разбор расхода",ex);}
        finally {loadingReport=false;}
    }
    private void Settings_Click(object sender,RoutedEventArgs e)=>Configure(null);
    private void App_Click(object sender,RoutedEventArgs e)=>Configure((AppGrid.SelectedItem as AppView)?.Exe);
    private async void Configure(string? path)
    {
        if(!ready) return;
        var dialog=new OptionsWindow(settings,path,paths){Owner=this};
        if(dialog.ShowDialog()!=true) return;
        try { Paths.Write(paths.Settings,dialog.Value); if(settings.PrivateScreen!=dialog.Value.PrivateScreen) live?.Close(); settings=dialog.Value; Palette.Use(settings.Theme); RefreshConnection(); revision++; await RefreshAsync(); }
        catch(Exception ex) { Error("Настройки",ex); }
    }
}
