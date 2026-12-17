using System.Windows;
using System.Windows.Media;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal partial class ReportWindow : Window
{
    private sealed record Line(RouteUsage Route,string Place,bool Compare)
    {
        public string Received=>Format(Route.Received);
        public string Sent=>Format(Route.Sent);
        public string Total=>Format(Route.Total);
        public string Before=>Compare?Format(Route.Previous):"—";
        public string Delta=>Compare?Signed(Route.Delta):"—";
    }
    private readonly TrafficAnalysis analysis;
    private readonly AppUsage[] usage;
    private readonly Budget budget;
    private readonly DateOnly today;
    private readonly Dictionary<string,string> places=new();
    private bool ready;
    private Line? Selected => Routes.SelectedItem as Line;
    internal string? ConfigurePath {get;private set;}
    private static string Signed(long value)=> (value>0?"+":value<0?"−":"")+Format(Math.Abs(value));

    internal ReportWindow(TrafficAnalysis report,AppUsage[] apps,Budget cycle,DateOnly date,string? app=null)
    {
        InitializeComponent();
        TitleBar.Attach(this);
        MaxHeight=SystemParameters.WorkArea.Height;
        MaxWidth=SystemParameters.WorkArea.Width;
        analysis=report; usage=apps; budget=cycle; today=date;
        Headline.Text=app==null?"Куда ушёл трафик?":"Расход  ·  "+app;
        Dates.Text=$"{report.Period.Label}    /    Ранее   {report.Period.Previous.Label}";
        Dates.ToolTip=Dates.Text;
        Coverage.Text=$"Дней с записями  {report.RecordedDays} из {report.Period.Days}   ·   Ранее  {report.PreviousDays} из {report.Period.Days}   ·   Неполные дни и паузы влияют на сравнение.";
        if(!report.Routes.Any(x=>x.Zone==TrafficZone.Foreign)) Scope.SelectedIndex=1;
        ready=true;
        Draw();
    }

    private void Filter(object sender,RoutedEventArgs e){ if(ready) Draw(); }
    private void Draw()
    {
        TrafficZone? zone=Scope.SelectedIndex switch
        {
            0=>TrafficZone.Foreign,2=>TrafficZone.Russia,3=>TrafficZone.Local,4=>TrafficZone.Unknown,_=>null
        };
        var search=Search.Text.Trim();
        var compare=analysis.PreviousDays>0 && analysis.RecordedDays>0;
        NewOnly.IsEnabled=compare;
        string Place(string code)=>places.TryGetValue(code,out var name)?name:places[code]=PublicIp.PlaceName(code);
        var matches=analysis.Routes.Where(x=>(zone==null || x.Zone==zone)
            && (NewOnly.IsChecked!=true || x.Previous==0 && x.Total>0)
            && (x.App.Contains(search,StringComparison.OrdinalIgnoreCase) ||
                x.Country.Contains(search,StringComparison.OrdinalIgnoreCase) ||
                Place(x.Country).Contains(search,StringComparison.OrdinalIgnoreCase))).ToArray();
        var items=matches.Select(x=>new Line(x,Place(x.Country),compare)).ToArray();
        Routes.Items.SortDescriptions.Clear();
        foreach(var col in Routes.Columns) col.SortDirection=null;
        Routes.ItemsSource=items;
        Routes.SelectedItem=items.FirstOrDefault();
        var total=matches.Sum(x=>x.Total);
        var delta=total-matches.Sum(x=>x.Previous);
        Volume.Text=Format(total);
        Change.Text=compare?Signed(delta):"Нет сравнения";
        Change.Foreground=(Brush)FindResource(!compare || delta==0?"Primary":delta>0?"Amber":"Mint");
        var leader=matches.GroupBy(x=>(x.App.ToUpperInvariant(),x.Exe.ToUpperInvariant()))
            .Select(g=>new {g.First().App,Sum=g.Sum(x=>x.Total)}).MaxBy(x=>x.Sum);
        Leader.Text=leader!=null && total>0?$"{leader.App}  ·  {leader.Sum*100d/total:N0}%":"—";
        Leader.ToolTip=Leader.Text;
        var growth=matches.MaxBy(x=>x.Delta);
        Insight.Text=matches.Length==0?"Нет записей. Измените фильтр или период.":
            compare && growth?.Delta>0?$"Максимальный рост   ·   {growth.App} → {Place(growth.Country)}   {Signed(growth.Delta)}":
            total>0?$"Больше всего по одному направлению   ·   {matches[0].App} → {Place(matches[0].Country)}   {Format(matches[0].Total)}":
            "За выбранный период расхода не зафиксировано";
        Insight.ToolTip=Insight.Text;
        DrawPlan();
    }
    private void SelectRoute(object sender,RoutedEventArgs e){ if(ready) DrawPlan(); }
    private void DrawPlan()
    {
        var row=Selected?.Route;
        var app=usage.FirstOrDefault(x=>x.App.Equals(row?.App,StringComparison.OrdinalIgnoreCase)
            && x.Exe.Equals(row?.Exe,StringComparison.OrdinalIgnoreCase));
        var plan=SavingsPlan.Estimate(budget,today,app?.Foreign??0,(Reduction.SelectedIndex+1)*25);
        Question.Text=row==null?"Выберите программу в таблице":$"Что, если сократить зарубежный трафик «{row.App}» на";
        Question.ToolTip=Question.Text;
        // Retain the chosen scenario when a filter temporarily leaves no matching data.
        Reduction.ToolTip=app?.Foreign>0?"Доля сокращения будущего зарубежного трафика":
            "Процент применится при выборе программы с зарубежным трафиком за текущий расчётный период.";
        Prediction.Text=row==null?"Здесь появится расчёт до конца текущего периода.":
            app?.Foreign>0?$"Прогноз на {budget.End:dd.MM}    {Format((long)Math.Min(budget.Forecast,9e18))}  →  {Format(plan.Forecast)}     ·     Экономия  {Format(plan.Savings)}":
            "У программы нет зарубежного трафика в текущем расчётном периоде.";
        Allowance.Text=budget.Limit<=0?"Месячный лимит не задан. Для расчёта дневного остатка укажите его в настройках.":
            $"Осталось {Format(plan.Remaining)}   ·   По {Format(plan.DailyAllowance)} в день с учётом сегодня   ·   "+
            (plan.OverLimit>0?$"Сверх лимита по прогнозу  {Format(plan.OverLimit)}":"По прогнозу лимита хватает");
        ConfigurePath=budget.Limit<=0 || string.IsNullOrWhiteSpace(row?.Exe)?null:row.Exe;
        ConfigureButton.Content=ConfigurePath==null?"Общий лимит":"Лимит и правила";
        ConfigureButton.ToolTip=ConfigurePath;
    }
    private void Configure_Click(object sender,RoutedEventArgs e)=>DialogResult=true;
}
