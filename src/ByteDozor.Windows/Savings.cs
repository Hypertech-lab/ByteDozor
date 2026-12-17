using System.Windows.Controls;
using Microsoft.Win32;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal sealed partial class PlusSettings
{
    public bool Neighbors {get;set;}
    public double Mbps {get;set;}
    public decimal DayGb {get;set;}
    public decimal WeekGb {get;set;}
    public decimal MonthGb {get;set;}
    public List<SaveRule> Schedule {get;set;}=[];
    public Dictionary<string,PlayProfile> Games {get;set;}=new();
    public int Accent {get;set;}
    public bool Compact {get;set;}
    public bool MiniGraph {get;set;}
    public bool English {get;set;}
    public double UiScale {get;set;}=1;
    public int[] Order {get;set;}=[];
}
internal sealed record SaveRule(string Exe,int From,int To,bool Mobile)
{
    public string When=>Mobile?"При раздаче":$"{From:00}:00 – {To:00}:00";
    internal bool Matches(int hour,bool mobile)=>Mobile?mobile:From<To?hour>=From && hour<To:From!=To && (hour>=From || hour<To);
}
internal sealed record WindowUsage(string Title,DateOnly Start,long Bytes,decimal Cap)
{
    internal bool Over=>Cap>0 && Bytes>=Cap*1_000_000_000m;
    internal string Mark=>Start.DayNumber+"-"+Cap;
    internal static WindowUsage[] For(IEnumerable<TrafficRow> data,DateOnly day,PlusSettings options)
    {
        var week=day.AddDays(-(((int)day.DayOfWeek+6)%7));
        var month=new DateOnly(day.Year,day.Month,1);
        long today=0,weekly=0,monthly=0;
        foreach(var row in data)
        {
            if(row.Day>day || row.Zone==TrafficZone.Local)continue;
            if(row.Day==day)today+=row.Total;
            if(row.Day>=week)weekly+=row.Total;
            if(row.Day>=month)monthly+=row.Total;
        }
        return [new("День",day,today,options.DayGb),new("Неделя",week,weekly,options.WeekGb),new("Месяц",month,monthly,options.MonthGb)];
    }
}
internal sealed class Economy
{
    private readonly HashSet<string> applied=new(StringComparer.OrdinalIgnoreCase);
    private long retry;
    internal bool Busy {get;private set;}
    internal bool Pending=>Busy || applied.Count>0;
    internal string Problem {get;private set;}="";
    internal string Status=>Problem==""?$"Временных ограничений · {applied.Count}":Problem;
    private static async Task Set(string exe,bool remove)
    {
        var command=GameSession.Policy(exe,true,remove);
        command.Environment["BYTEDOZOR_RULE"]="ByteDozor-Save-"+Bandwidth.Name(exe);
        await Bandwidth.Run(command);
    }
    internal async Task Sync(IEnumerable<SaveRule> rules,bool mobile,bool ending=false,Func<string,bool,Task>? run=null)
    {
        if(Busy || !ending && Environment.TickCount64<retry)return;
        Busy=true;
        try
        {
            var wanted=rules.Where(x=>x.Matches(DateTime.Now.Hour,mobile)).Select(x=>x.Exe).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Problem="";
            foreach(var path in applied.Except(wanted,StringComparer.OrdinalIgnoreCase).Concat(wanted.Except(applied,StringComparer.OrdinalIgnoreCase)).ToArray())
            {
                var remove=applied.Contains(path);
                try
                {
                    await (run??Set)(path,remove);
                    if(remove)applied.Remove(path);else applied.Add(path);
                }
                catch(Exception){Problem="Не удалось "+(remove?"снять":"добавить")+" ограничение для "+Path.GetFileName(path)+". Повтор через минуту.";retry=Environment.TickCount64+60000;}
            }
        }
        finally{Busy=false;}
    }
}
internal partial class CenterWindow
{
    private void SavingsPage()
    {
        var now=DateTime.Now;
        var caps=WindowUsage.For(rows,DateOnly.FromDateTime(now),Options);
        var inputs=caps.Select(x=>Box(x.Cap.ToString(),80)).ToArray();
        var rate=Box(prefs.PricePerGb.ToString(),85);
        var summary=Hint();var prices=Hint();var status=Hint();
        var rank=Table(156,("Приложение","App",2),("Зарубежный трафик","Used",1.5),("Стоимость","Cost",1));
        void Reload()
        {
            summary.Text=string.Join("       ",WindowUsage.For(rows,DateOnly.FromDateTime(now),Options).Select(x=>x.Title+"   "+Format(x.Bytes)+(x.Over?"   ⚠":"")));
            var start=Budget.PeriodStart(DateOnly.FromDateTime(now),prefs.StartDay);
            var data=TrafficStore.GroupApps(rows.Where(x=>x.Day>=start && x.Zone==TrafficZone.Foreign)).OrderByDescending(x=>x.Total).ToArray();
            var budget=Budget.Calculate(now,prefs.StartDay,data.Sum(x=>x.Total),prefs.Limit);
            prices.Text=$"Зарубежный трафик с {start:dd.MM}    ·    {Format(budget.Used)}    ·    "+(prefs.PricePerGb==0?"Укажите цену 1 ГБ":$"прогноз к {budget.End:dd.MM}  {budget.Forecast/1e9*(double)prefs.PricePerGb:N2} ₽");
            rank.ItemsSource=data.Take(30).Select(x=>new{x.App,Used=Format(x.Total),Cost=prefs.PricePerGb==0?"—":$"{x.Total/1e9*(double)prefs.PricePerGb:N2} ₽"}).ToArray();
        }
        Reload();
        var hours=Enumerable.Range(0,24).Select(x=>$"{x:00}:00").ToArray();
        var from=Choice(hours,8,100);var to=Choice(hours,23,100);var mobile=Flag("Только при раздаче с телефона, весь день",false);
        mobile.Click+=(_,_)=>from.IsEnabled=to.IsEnabled=mobile.IsChecked!=true;
        var list=Table(140,("Путь к программе","Exe",3),("Блокировать","When",1));
        list.ItemsSource=Options.Schedule.ToArray();
        void Change(SaveRule? item)
        {
            var old=Options.Schedule;
            Options.Schedule=old.Where(x=>x!=list.SelectedItem as SaveRule || item!=null).ToList();
            if(item!=null && !Options.Schedule.Contains(item))Options.Schedule.Add(item);
            try{Save();}catch{Options.Schedule=old;throw;}
            list.ItemsSource=Options.Schedule.ToArray();
        }
        Page(Card("Лимиты интернета",summary,Hint("Уведомления о суммарном внешнем трафике. Неделя с понедельника, месяц с первого числа. 0 отключает лимит."),
            Line(Hint("День, ГБ"),inputs[0],Hint("Неделя"),inputs[1],Hint("Месяц"),inputs[2],Hint("₽ / ГБ за рубеж"),rate),
            Act("Сохранить лимиты и цену",()=>{
                decimal Parse(TextBox b)=>decimal.TryParse(b.Text,out var n) && n>=0 && n<=1000000?n:throw new InvalidDataException("Укажите число от 0 до 1 000 000.");
                (Options.DayGb,Options.WeekGb,Options.MonthGb,prefs.PricePerGb)=(Parse(inputs[0]),Parse(inputs[1]),Parse(inputs[2]),Parse(rate));Save();Reload();
            },true)),
            Card("Расписание программ",Hint("На выбранное время закрываются новые исходящие интернет-подключения программы через брандмауэр Windows. Для переноса загрузки на ночь выберите клиент с автодокачкой. Возобновление зависит от клиента. Раздача определяется по названию сети или адаптера."),
                mobile,Line(Hint("С"),from,Hint("до"),to,Act("Выбрать программу",()=>{
                    var picker=new OpenFileDialog{Filter="Программа Windows|*.exe"};
                    if(picker.ShowDialog(this)!=true)return;
                    Bandwidth.Command(picker.FileName,0,2,false);
                    var item=new SaveRule(picker.FileName,from.SelectedIndex,to.SelectedIndex,mobile.IsChecked==true);
                    if(!item.Mobile && item.From==item.To)throw new InvalidDataException("Выберите разные часы.");
                    if(Confirm("Разрешить БайтДозору временно блокировать интернет через брандмауэр при работе программы?\n"+item.Exe+"\n"+item.When))Change(item);
                }),Act("Снять",()=>{if(list.SelectedItem is SaveRule r && Confirm("Снять ограничение для "+r.Exe+"?"))Change(null);})),list,status),
            Card("Самые затратные программы",prices,rank));
        refreshers.Add((10,()=>status.Text=(ledger.MobileActive?"Обнаружена мобильная сеть. ":"")+ScheduleStatus()));
    }
}
