using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed partial class PlusSettings
{
    public bool AskApps {get;set;}
    public HashSet<string> Approved {get;set;}=[];
    public bool InspectSignatures {get;set;}
    public bool SmartAlerts {get;set;}=true;
    public bool Reports {get;set;}=true;
    public bool DailyTheme {get;set;}
    public int KeepDays {get;set;}
    public bool Transparent {get;set;}
    public int OwlStyle {get;set;}
    public bool Pet {get;set;}
    public bool GraphWidget {get;set;}=true;
    public bool WidgetDetails {get;set;}=true;
    public HashSet<string> AutoPlay {get;set;}=[];
}
internal static class Emergency
{
    internal static ProcessStartInfo Command(string name,bool stop)
    {
        if(!Guid.TryParseExact(name,"N",out _))throw new InvalidDataException();
        var cmd=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
            {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory,RedirectStandardOutput=true};
        cmd.Environment["BD_TEMP"]="ByteDozor-Timed-"+name;
        cmd.Environment["BD_STOP"]=stop?"1":"0";
        foreach(string a in new[]{"-NoProfile","-NonInteractive","-Command"})cmd.ArgumentList.Add(a);
        cmd.ArgumentList.Add("""
            $ErrorActionPreference='Stop'
            Import-Module (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\Modules\NetSecurity\NetSecurity.psd1')
            $n=$env:BD_TEMP
            if($env:BD_STOP -eq '1'){
                if(Get-NetFirewallRule -Name $n -PolicyStore ActiveStore -ErrorAction SilentlyContinue){
                    Remove-NetFirewallRule -Name $n -PolicyStore ActiveStore -Confirm:$false
                }
                exit 0
            }
            try {
                New-NetFirewallRule -Name $n -DisplayName $n -Direction Outbound -RemoteAddress Internet -Action Block -PolicyStore ActiveStore | Out-Null
                [Console]::WriteLine('READY')
                Start-Sleep -Seconds 60
            } finally {
                if(Get-NetFirewallRule -Name $n -PolicyStore ActiveStore -ErrorAction SilentlyContinue){
                    Remove-NetFirewallRule -Name $n -PolicyStore ActiveStore -Confirm:$false
                }
            }
            """);
        return cmd;
    }
    internal static async Task Start(Window owner)
    {
        string id=Guid.NewGuid().ToString("N");
        using var worker=Process.Start(Command(id,false))??throw new IOException("Ошибка запуска Windows.");
        var output=await worker.StandardOutput.ReadLineAsync();
        if(output!="READY")throw new IOException("Windows не подтвердила применение правила.");
        var done=new TaskCompletionSource();
        var button=new Button{Content="Восстановить сейчас",Padding=new Thickness(15,10,15,10),Margin=new Thickness(20)};
        var dialog=new Window{Owner=owner,Content=button,SizeToContent=SizeToContent.WidthAndHeight,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
        button.Click+=(_,_)=>dialog.Close();
        dialog.Closed+=(_,_)=>done.TrySetResult();
        var end=DateTime.UtcNow.AddSeconds(60);
        try
        {
            dialog.Show();
            while(!worker.HasExited && !done.Task.IsCompleted && end>DateTime.UtcNow)
            {
                dialog.Title="Пауза · "+Math.Ceiling((end-DateTime.UtcNow).TotalSeconds)+" с";
                await Task.WhenAny(done.Task,Task.Delay(500));
            }
        }
        finally
        {
            if(dialog.IsVisible)dialog.Close();
            await Bandwidth.Run(Command(id,true));
        }
    }
}
internal partial class CenterWindow
{
    internal HashSet<string> Requests=new(StringComparer.OrdinalIgnoreCase);
    internal HashSet<string> Once=new(StringComparer.OrdinalIgnoreCase);
    private void FirewallPage()
    {
        var ask=Flag("Запрашивать решение при обнаружении новой программы",Options.AskApps);
        var pending=Choice(["Нет новых программ"],0,380);
        string[] shown=[];
        var path=Hint("Выберите программу или запрос из списка.");
        var scope=Choice(["Все сети","Частная","Общедоступная"],0,180);
        var names=WatchWindow.atlas.Value.Where(x=>x.Code.Length==2 && x.Code.All(char.IsAsciiLetter) && x.Code is not ("ZZ" or "EU" or "AP" or "XX")).OrderBy(x=>x.Name).ToArray();
        var region=Choice(["Все адреса",..names.Select(x=>x.Name+" · "+x.Code)],0,260);
        var grid=Table(154,("Программа","App",3),("Назначение","Region",1.2),("Профиль","Scope",1.2));
        async Task Read()=>grid.ItemsSource=await Task.Run(AccessRules.Screen);
        string app="";
        pending.SelectionChanged+=(_,_)=>{if(pending.SelectedItem is string s && Path.IsPathFullyQualified(s))path.Text=app=s;};
        void Permit(bool always)
        {
            if(pending.SelectedItem is not string key || !Requests.Contains(key))throw new InvalidOperationException("Выберите запрос.");
            if(always){Options.Approved.Add(key.ToUpperInvariant());desk.Undecided.Remove(key.ToUpperInvariant());desk.Save();Save();}else Once.Add(key);
            Requests.Remove(key);
        }
        Page(Card("Новые подключения",ask,Hint("Запрос появляется после первого обнаруженного обмена. Решение влияет на следующие подключения. Разрешение отключает запросы БайтДозора и сохраняет другие правила Windows."),
            Line(Act("Сохранить",()=>{Options.AskApps=ask.IsChecked==true;Save();}),pending),
            Line(Act("Разрешить до выхода",()=>Permit(false)),Act("Разрешить всегда",()=>Permit(true)),
            Act("Сбросить решения",()=>{if(Confirm("Очистить запомненные разрешения БайтДозора?")){Options.Approved.Clear();Once.Clear();Save();}}))),
            Card("Правило для программы",path,Line(Act("Выбрать EXE",()=>{
                var p=new OpenFileDialog{Filter="Программа Windows|*.exe"};
                if(p.ShowDialog(this)==true){Bandwidth.Command(p.FileName,0,2,false);path.Text=app=p.FileName;}
            }),scope,region),
            Line(Btn("Заблокировать",async ()=>{
                var selected=app;Bandwidth.Command(selected,0,2,false);
                var country=region.SelectedIndex==0?"ALL":names[region.SelectedIndex-1].Code;
                var profile=scope.SelectedIndex switch{1=>2,2=>4,_=>7};
                if(!Confirm($"Создать постоянное исходящее правило брандмауэра Windows для {selected}?\n{scope.SelectedItem} · {region.SelectedItem}\n«Все адреса» включает локальную сеть. Определение страны по IP приблизительно."))return;
                await Task.Run(()=>AccessRules.Apply(selected,country=="ALL"?["*"]:AccessRules.Plan(selected,country),null,profile,country));
                Requests.Remove(selected);desk.Undecided.Remove(selected.ToUpperInvariant());desk.Save();await Read();
            },true),Btn("Показать правила",Read),Btn("Снять выбранное",async ()=>{
                if(grid.SelectedItem is not AccessRules.ScreenRule rule || !Confirm($"Удалить правило для {rule.App}, {rule.Region}, {rule.Scope}?"))return;
                await Task.Run(()=>AccessRules.RemoveScreen(rule));await Read();
            })),grid),
            Card("Экстренная пауза",Hint("На 60 секунд заблокировать исходящие интернет-подключения всех программ. Не используйте во время удалённого управления компьютером."),
                Btn("Пауза на 60 секунд",async ()=>{
                    if(Confirm("Ограничить интернет на компьютере на минуту? При аварийном завершении системного таймера для снятия правила может потребоваться перезагрузка Windows."))await Emergency.Start(this);
                })));
        refreshers.Add((12,()=>{
            if(pending.IsDropDownOpen || prefs.PrivateScreen)return;
            var next=Requests.Order().ToArray();
            if(shown.SequenceEqual(next))return;
            shown=next;pending.ItemsSource=shown.Length==0?new[]{"Нет новых программ"}:shown;pending.SelectedIndex=0;
        }));
    }
    private void AdvancedPage()
    {
        var rules=shield?.Rules??ShieldRules.Empty;
        TextBox Multi(string[] contents)=>new(){Text=string.Join("\n",contents),AcceptsReturn=true,MinHeight=60,MaxHeight=110,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxLength=12000};
        var masks=Multi(rules.Patterns);var sources=Multi(rules.Sources);
        var telemetry=Flag("Телеметрия",rules.Telemetry);var analytics=Flag("Аналитика",rules.Analytics);
        var daily=Flag("Обновлять ежедневно",rules.Auto);
        var check=Box("",290);var info=Hint();var summary=Hint();var status=Hint();
        var bars=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Height=90};
        static string[] Lines(TextBox b)=>b.Text.Split(['\r','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
        Page(Card("Сайт не работает",Line(check,Act("Проверить адрес",()=>info.Text=shield!.Troubleshoot(check.Text),true)),info,
            Line(Btn("Разрешить на 10 минут",()=>Temporary(Uri.TryCreate(check.Text,UriKind.Absolute,out var u)?u.IdnHost:check.Text)),Act("Подписки и исключения",ShowSubscriptions))),
            Card("Собственные фильтры",Line(analytics,telemetry,daily),Hint("Маски поддоменов, по одной на строку. Например, *.ads.example. Сам корневой домен не блокируется."),masks,
                Hint("До трёх HTTPS-ссылок на списки доменов или hosts. Загрузка только с российских IP по встроенной базе. Не указывайте ссылки с ключами доступа."),sources,
                Line(Btn("Применить фильтры",async ()=>{
                    if(!Confirm("Сохранить правила Щита? При наличии ссылок списки будут загружены напрямую. Их серверы увидят IP компьютера."))return;
                    await shield!.CustomLists(Lines(sources),Lines(masks),analytics.IsChecked==true,telemetry.IsChecked==true,daily.IsChecked==true,stop.Token);
                },true)),status),
            Card("Блокировки за 30 дней",bars,summary,Hint("Сводка браузеров за сеанс основана на User-Agent. Для некоторых запросов браузер определить нельзя.")));
        void ShowSubscriptions(){Dispatcher.BeginInvoke(new Action(()=>Select(6)));}
        if(shield==null){Pages.Children[18].IsEnabled=false;return;}
        long last=-1;
        refreshers.Add((18,()=>{
            status.Text=$"Импортировано · {shield.Rules.Imported.Length:N0}    "+shield.CustomStatus;
            var d=DateOnly.FromDateTime(DateTime.Today);
            var days=shield.Stats.History.Where(x=>x.Date>=d.AddDays(-29)).ToArray();
            var total=days.Sum(x=>x.Total);
            if(last==total)return;
            last=total;bars.Children.Clear();
            long max=Math.Max(1,days.Select(x=>x.Total).DefaultIfEmpty(0).Max());
            for(int i=29;i>=0;i--)
            {
                var date=d.AddDays(-i);var n=days.FirstOrDefault(x=>x.Date==date)?.Total??0;
                bars.Children.Add(new Border{Background=(Brush)FindResource(n==0?"Line":"Mint"),Margin=new Thickness(2,0,2,0),VerticalAlignment=VerticalAlignment.Bottom,Height=2+86d*n/max,CornerRadius=new CornerRadius(3),ToolTip=$"{date:dd.MM} · {n:N0}"});
            }
            summary.Text=$"Всего {total:N0}   ·   "+shield.Stats.BrowserSummary;
        }));
    }
}
