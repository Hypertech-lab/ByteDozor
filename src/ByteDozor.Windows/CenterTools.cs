using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal partial class CenterWindow
{
    private readonly DeskData desk;
    private readonly List<(int Page,Action Run)> refreshers=[];
    internal Func<bool,Task<string>> CheckCounters=_=>Task.FromResult("Нет данных от счётчика");
    internal Func<string> ScheduleStatus=()=>"";
    internal Func<string> GameStats=()=>"";
    private static T Fill<T>(T box,params UIElement[] children) where T:Panel
    {foreach(var item in children)box.Children.Add(item);return box;}
    private void Page(params UIElement[] items)=>Pages.Children.Add(Fill(new StackPanel(),items));
    private Border Card(string text,params UIElement[] items)=>new(){Style=(Style)FindResource("Card"),
        Child=Fill(new StackPanel(),[new TextBlock{Text=text,Style=(Style)FindResource("Title")},..items])};
    private TextBlock Hint(string text="")=>new(){Text=text,Style=(Style)FindResource("Hint"),TextWrapping=TextWrapping.Wrap};
    private static WrapPanel Line(params FrameworkElement[] items)
    {
        foreach(var x in items)x.Margin=new Thickness(0,4,10,6);
        return Fill(new WrapPanel(),items);
    }
    private Button Btn(string label,Func<Task> job,bool primary=false)
    {
        var b=new Button{Content=label,HorizontalAlignment=HorizontalAlignment.Left};
        if(primary)b.Style=(Style)FindResource("ActionButton");
        b.Click+=async (_,_)=>await Work(job);
        return b;
    }
    private Button Act(string label,Action action,bool primary=false)=>Btn(label,()=>{action();return Task.CompletedTask;},primary);
    private static TextBox Box(string value="",double width=150)=>new(){Text=value,Width=width,MaxLength=128,VerticalContentAlignment=VerticalAlignment.Center};
    private static CheckBox Flag(string title,bool on)=>new(){IsChecked=on,Content=title,Margin=new Thickness(0,4,0,8)};
    private static ComboBox Choice(string[] items,int selected=0,double width=170)=>new(){ItemsSource=items,SelectedIndex=Math.Clamp(selected,0,items.Length-1),Width=width,MinHeight=32};
    private static DataGrid Table(double height,params (string Title,string Key,double Size)[] cols)
    {
        var grid=new DataGrid{AutoGenerateColumns=false,CanUserAddRows=false,IsReadOnly=true,SelectionMode=DataGridSelectionMode.Single,Height=height,Margin=new Thickness(0,8,0,8)};
        foreach(var (name,key,size) in cols)grid.Columns.Add(new DataGridTextColumn{Header=name,Binding=new Binding(key),Width=new DataGridLength(size,DataGridLengthUnitType.Star),MinWidth=Math.Max(65,name.Length*8+20)});
        return grid;
    }
    private void RefreshTools(){foreach(var (i,refresh) in refreshers)if(tab==i)refresh();}
    private void BuildTools(string home)
    {
        GuardPage();SpeedPage();HomePage();InboxPage();SavingsPage();GlobePage(home);
        PlayerTools((StackPanel)Pages.Children[4]);
        Appearance((StackPanel)Pages.Children[5]);
        FirewallPage();AnalysisPage();DiagnosticsPage();PrivacyPage();PhonePage();ServicePage();AdvancedPage();
    }
    private async void Short_Click(object sender,RoutedEventArgs e)
    {
        if(Events.SelectedItem is not BlockEvent item){Status.Text="Выберите запись в журнале.";return;}
        await Work(()=>Temporary(item.Domain));
    }
    private async Task Temporary(string name)
    {
        if(shield==null)throw new InvalidOperationException("Щит недоступен");
        if(Confirm("Разрешить "+name+" в Щите на 10 минут? Защита этого домена будет временно отключена."))await shield.AllowBriefly(name,DateTimeOffset.UtcNow);
    }
    private static string Browsers()
    {
        var names=new List<string>();
        foreach(var (exe,title) in new[]{("msedge","Edge"),("chrome","Chrome / Chromium"),("browser","Яндекс Браузер"),("firefox","Firefox"),("opera","Opera"),("brave","Brave"),("vivaldi","Vivaldi")})
        {
            try
            {
                var processes=Process.GetProcessesByName(exe);
                if(processes.Length>0)names.Add(title);
                foreach(var p in processes)p.Dispose();
            }
            catch(Exception){}
        }
        return names.Count==0?"":"Обнаружены процессы браузеров · "+string.Join(", ",names);
    }
    private void GuardPage()
    {
        var flags=Shield.FeedNames.Select((s,i)=>Flag(s,((shield?.Rules.ExtraFeeds??0)&(1<<i))!=0)).ToArray();
        var running=Hint();long checkAt=0;
        var result=Hint();var stats=Hint();var subs=Hint();var test=Hint();var temp=Hint();var input=Box("",240);
        async Task Diagnose(bool fix)
        {
            if(fix && !Confirm("При необходимости перезапустить встроенный счётчик и восстановить подключение Щита к параметрам прокси Windows? Чужие правила и история останутся без изменений."))return;
            var lines=new List<string>();
            async Task Part(string label,Func<Task<string>> action)
            {
                try{lines.Add(label+"  ·  "+await action());}
                catch(Exception ex){lines.Add(label+"  ·  "+ex.GetBaseException().Message);}
                result.Text=string.Join("\n",lines);
            }
            await Part("История SQLite",()=>Task.Run(paths.Store.QuickCheck));
            string[] missing=[];
            await Part("Правила БайтДозора",()=>Task.Run(()=>{
                var apps=AccessRules.Applications();
                missing=apps.Where(p=>!string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p) && !p.StartsWith(@"\\") && Directory.Exists(Path.GetDirectoryName(p)) && !File.Exists(p)).ToArray();
                return $"{apps.Length} приложений, отсутствующих файлов — {missing.Length}";
            }));
            if(fix && missing.Length>0 && Confirm("Снять собственные правила для отсутствующих программ? Будут удалены и правила профилей для этих путей.\n"+string.Join("\n",missing)))
                await Part("Очистка",()=>Task.Run(()=>{foreach(var exe in missing)if(!File.Exists(exe))AccessRules.Remove(exe);return "Проверено путей · "+missing.Length;}));
            if(shield!=null)await Part("Щит",()=>shield.Diagnose(fix,stop.Token));
            await Part("Сбор трафика",()=>CheckCounters(fix));
        }
        string Url()=>shield?.ProbeUrl??throw new InvalidOperationException("Включите Щит в разделе «Защита».");
        Page(Card("Проверка браузера",running,test,Line(Act("Проверить браузер",()=>Process.Start(new ProcessStartInfo(Url()){UseShellExecute=true}),true),
            Act("Копировать ссылку",()=>Clipboard.SetText(Url()))),
            Hint("Откроется локальная страница в браузере по умолчанию. Для проверки другого браузера откройте в нём эту же ссылку. Результат появится через 16 секунд."),stats),
            Card("Подписки",Line(flags),Line(Btn("Применить и обновить",async ()=>{
                if(shield==null)throw new InvalidOperationException("Щит недоступен.");
                var mask=Enumerable.Range(0,3).Sum(i=>flags[i].IsChecked==true?1<<i:0);
                if(mask!=0 && !Confirm("Загрузить выбранные списки с pgl.yoyo.org, GitHub или malware-filter.gitlab.io? Серверы выбранных списков увидят ваш IP. При включённом автообновлении списки обновляются ежедневно."))return;
                await shield.Subscribe(mask,stop.Token);
            },true)),subs),
            Card("Временное исключение",Line(input,Btn("Разрешить на 10 минут",()=>Temporary(input.Text))),temp),
            Card("Диагностика",Hint("Локальный обмен TCP и UDP, база истории, правила доступа и прокси Windows."),
                Line(Btn("Проверить",()=>Diagnose(false)),Btn("Проверить и исправить",()=>Diagnose(true),true)),result));
        refreshers.Add((6,()=>{
            if(Environment.TickCount64>=checkAt && !prefs.PrivateScreen){checkAt=Environment.TickCount64+15000;running.Text=Browsers();}
            test.Text=shield?.ProbeStatus??"Щит недоступен";
            long ads=shield?.Stats.Totals(DateOnly.FromDateTime(DateTime.Now)).Today.Ads??0;
            stats.Text=$"Сегодня · {ads:N0} запросов рекламы   ·   ≈ {Format(ads*50000)} при условных 50 КБ за запрос. Фактический размер неизвестен.";
            subs.Text=shield?.FeedStatus;temp.Text=prefs.PrivateScreen?"":shield?.ShortAllow;
        }));
    }
    private void SpeedPage()
    {
        var plan=Box(Options.Mbps.ToString(),92);var best=Hint();var last=Hint();
        var grid=Table(245,("Дата","Time",1.5),("↓ / ↑ Мбит/с","Speed",1.4),("Пинг / Δ мс","Latency",1.2),("Без ответа","Loss",1),("Тариф","Ratio",.8));
        void ShowTests()
        {
            grid.ItemsSource=desk.Tests.ToArray();
            best.Text=LineMeter.Best(desk.Tests);
            last.Text=desk.Tests.FirstOrDefault() is {} t?$"↓ {t.Down:N1} Мбит/с    ↑ {t.Up:N1} Мбит/с     ·     {t.Ratio} от тарифа     ·     {t.Time}":"Замеров пока нет";
        }
        ShowTests();
        Page(Card("Скорость интернета",last,Line(Hint("Тариф, Мбит/с"),plan,Btn("Начать замер",async ()=>{
            if(!double.TryParse(plan.Text,out var mb) || !(mb>=0 && mb<=1000000))throw new InvalidDataException("Укажите скорость тарифа или 0.");
            if(!Confirm("Выполнить замер через speed.cloudflare.com? Расход около 12 МБ плюс служебный трафик. Сервер увидит ваш IP."))return;
            Status.Text="Измеряем задержку, приём и передачу…";
            var sample=await LineMeter.Run(mb,stop.Token);
            desk.Tests.Insert(0,sample);desk.Tests=desk.Tests.Take(500).ToList();desk.Save();
            Options.Mbps=mb;Save();ShowTests();
        },true)),Hint("Один поток HTTPS. Пинг и джиттер по 10 запросам ICMP. Если сервер не отвечает на ICMP, это ещё не означает потерю данных.")),
        Card("История по дням и часам",best,grid,Line(Act("Отчёт для провайдера",()=>{
            if(desk.Tests.Count==0)throw new InvalidOperationException("Сначала выполните замер.");
            var save=new SaveFileDialog{Filter="Текст|*.txt",FileName="ByteDozor-Speed-"+DateTime.Now.ToString("yyyyMMdd")+".txt"};
            if(save.ShowDialog(this)==true)File.WriteAllText(save.FileName,LineMeter.Report(desk.Tests),System.Text.Encoding.UTF8);
        }))));
    }
    private void HomePage()
    {
        var check=Flag("Проверять кэш раз в минуту и сообщать о новых устройствах",Options.Neighbors);
        var grid=Table(260,("Имя","Alias",1),("IP","Ip",1.2),("MAC","Mac",1.55),("Производитель","Vendor",1.4),("Впервые","Since",1.1),("Замечено","Seen",1.1),("Визиты","Visits",.7));
        var info=Hint();var alias=Box("",220);
        grid.SelectionChanged+=(_,_)=>alias.Text=(grid.SelectedItem as KnownDevice)?.Alias??"";
        Page(Card("Домашняя сеть",info,Hint("Только локальные IPv4-адреса из кэша соседей Windows. Запись может сохраняться после отключения. Новый визит отмечается после перерыва более трёх минут. Справочник IEEE работает локально."),
            check,Line(Act("Сохранить",()=>{Options.Neighbors=check.IsChecked==true;Save();}),Btn("Обновить сейчас",()=>desk.Scan(stop.Token,(a,b)=>desk.Note("Устройства",a,b)),true))),
            Card("Знакомые устройства",grid,Line(alias,Act("Задать имя",()=>{
                if(grid.SelectedItem is not KnownDevice d)throw new InvalidOperationException("Выберите устройство.");
                int i=desk.Devices.FindIndex(x=>x.Mac==d.Mac);
                if(i>=0)desk.Devices[i]=desk.Devices[i] with{Alias=alias.Text.Trim()};
                desk.Save();grid.ItemsSource=desk.Devices.ToArray();
            }),Act("Очистить",()=>{if(Confirm("Удалить локальную историю устройств вместе с именами?")){desk.Devices.Clear();desk.Save();grid.ItemsSource=null;}}))));
        if(prefs.PrivateScreen){Pages.Children[8].IsEnabled=false;info.Text="Сведения скрыты в приватном режиме.";return;}
        KnownDevice? head=null;
        refreshers.Add((8,()=>{
            info.Text="Сигнал Wi-Fi · "+desk.Signal+"     "+(desk.Scanning?"Чтение…":desk.DeviceStatus);
            if(head!=desk.Devices.FirstOrDefault() && !alias.IsKeyboardFocusWithin && !grid.IsKeyboardFocusWithin)
            {var old=grid.SelectedItem as KnownDevice;head=desk.Devices.FirstOrDefault();grid.ItemsSource=desk.Devices.ToArray();grid.SelectedItem=desk.Devices.Find(x=>x.Mac==old?.Mac);}
        }));
    }
    private void InboxPage()
    {
        var search=Box("",210);var category=Choice(["Все события","Сеть","Лимиты","Программы","Щит","Устройства","Обновления","Игры","Отчёты"]);
        var grid=Table(342,("Время","Time",1),("Раздел","Category",1),("Событие","Title",1.8),("Описание","Message",3));
        var detail=Hint();Notice? top=null;
        void ShowList()
        {
            top=desk.Items.FirstOrDefault();
            grid.ItemsSource=prefs.PrivateScreen?null:desk.Find(category.SelectedIndex==0?"":category.SelectedItem?.ToString()??"",search.Text);
        }
        search.TextChanged+=(_,_)=>ShowList();category.SelectionChanged+=(_,_)=>ShowList();
        grid.SelectionChanged+=(_,_)=>detail.Text=grid.SelectedItem is Notice n?n.Title+" · "+n.Message:"";
        Page(Card("Центр уведомлений",Hint(prefs.PrivateScreen?"История скрыта в приватном режиме.":"Последние 500 событий на этом компьютере. Выберите строку, чтобы прочитать её полностью."),
            Line(category,Hint("Поиск"),search,Act("Очистить историю",()=>{if(Confirm("Удалить все уведомления из истории?")){desk.Items.Clear();desk.Save();ShowList();}})),grid,detail));
        ShowList();refreshers.Add((9,()=>{if(top!=desk.Items.FirstOrDefault())ShowList();}));
    }
}
