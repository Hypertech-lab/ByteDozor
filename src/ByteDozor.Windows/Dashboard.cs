using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

public partial class MainWindow
{
    private Brush Amber=>(Brush)FindResource("Amber");
    private Brush Mint=>(Brush)FindResource("Mint");
    private void DrawBudget(Budget b)
    {
        CycleText.Text=$"{b.Start:dd.MM.yyyy} — {b.End:dd.MM.yyyy}";
        LimitText.Text=b.Limit==0 ? "Лимит не задан" : $"{Format(b.Used)} из {Format(b.Limit)}";
        LimitText.ToolTip=LimitText.Text;
        LimitBar.Value=Math.Min(100,b.Percent);
        LimitBar.Foreground=b.Percent>=80?Amber:Mint;
        ForecastText.Text=b.Limit==0?$"Зарубежный за период · {Format(b.Used)}":
            $"{b.Percent:N1}%   ·   Прогноз {Format((long)Math.Min(b.Forecast,9e18))}";
        ForecastText.ToolTip="Прогноз по средней скорости расхода с начала расчётного периода. Пропуски в истории снижают оценку.";
    }
    private void DrawChart(TrafficRow[] rows,int period,DateOnly today,DateOnly? since)
    {
        var foreign=rows.Where(r=>r.Zone==TrafficZone.Foreign).ToArray();
        bool hours=period==0;
        var first=since??rows.Select(r=>r.Day).DefaultIfEmpty(today).Min();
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
        ChartStart.Text=hours?"00:00":first.ToString("dd.MM.yyyy");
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
            Bars.Children.Add(new Border{Child=bar,Background=Brushes.Transparent,ToolTip=$"{label}  ·  {Format(values[i])}"});
        }
    }
    private void Settings_Click(object sender,RoutedEventArgs e)=>Configure(null);
    private void App_Click(object sender,RoutedEventArgs e)=>Configure((AppGrid.SelectedItem as AppView)?.Exe);
    private async void Configure(string? path)
    {
        if(!ready) return;
        var dialog=new OptionsWindow(settings,path,paths){Owner=this};
        if(dialog.ShowDialog()!=true) return;
        try { Paths.Write(paths.Settings,dialog.Value); settings=dialog.Value; RefreshConnection(); revision++; await RefreshAsync(); }
        catch(Exception ex) { Error("Настройки",ex); }
    }
}
