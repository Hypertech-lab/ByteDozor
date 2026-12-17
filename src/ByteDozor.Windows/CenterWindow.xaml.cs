using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ByteDozor.Core;
using Microsoft.Win32;

namespace ByteDozor.Windows;

internal partial class CenterWindow : Window
{
    private readonly Preferences prefs;
    private PlusSettings Options=>prefs.Plus;
    private readonly Paths paths;
    private readonly TrafficRow[] rows;
    private readonly LinkMonitor monitor;
    private readonly NetworkLedger ledger;
    private readonly Shield? shield;
    private readonly GameSession game;
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(2)};
    private readonly CancellationTokenSource stop=new();
    private bool ready,busy,sampling;
    private int tab;
    private long readAt;
    private ResourceSampler? sampler;
    private BitmapSource? poster;
    private DateOnly month;
    private string custom,background,scheduled="";
    internal FamilyAccess? FamilyRules;
    internal Func<string> ProviderName=()=>"—", BackgroundUsage=()=>"";
    internal Func<RunningApp?> Suggestion=()=>null;
    internal Func<Task> EndGame=()=>Task.CompletedTask;
    internal Action Changed=()=>{};
    internal CenterWindow(TrafficRow[] data,Preferences preferences,Paths files,ConnectionHistory history,NetworkLedger networks,Shield? guard,GameSession session,int initial,DeskData? activity=null,string home="")
    {
        rows=data;prefs=preferences;paths=files;monitor=history.Quality;ledger=networks;shield=guard;game=session;
        desk=activity??new();
        InitializeComponent();
        TitleBar.Attach(this);
        MaxHeight=SystemParameters.WorkArea.Height;MaxWidth=SystemParameters.WorkArea.Width;
        foreach(var name in new[]{"Умный дозор","Мои сети","Защита","Ресурсы","Игровой режим","Виджет и система","Щит и проверка","Скорость","Домашняя сеть","Уведомления","Экономия","3D-глобус","Сетевой экран","Анализ трафика","Диагностика сети","Приватность","Телефон","Обслуживание","Фильтры Щита"})
        {
            var i=Navigation.Children.Count;
            var icon="\uE80F\uE968\uEA18\uE9D9\uE7FC\uE713\uE72E\uEC4A\uE701\uEA8F\uEC0A\uE774\uE83D\uE9D2\uE9CE\uE72E\uE8EA\uE90F\uE71C"[i];
            var item=new Button{Content=name,Tag=icon.ToString(),ContentTemplate=(DataTemplate)FindResource("MenuLabel"),Margin=new Thickness(0,0,0,4),Padding=new Thickness(9,8,9,8),HorizontalContentAlignment=HorizontalAlignment.Left};
            item.Click+=(_,_)=>Select(i);
            Navigation.Children.Add(item);
        }
        var now=DateTime.Now;
        Stamp.Text=now.ToString("dd MMMM yyyy    ·    HH:mm");
        foreach(var line in Insights.Advice(data,now,prefs,monitor))
            Advice.Children.Add(new TextBlock{Text="•   "+line,Margin=new Thickness(0,4,0,6),TextWrapping=TextWrapping.Wrap});
        Remember.IsChecked=Options.History;
        Remember.IsEnabled=!prefs.PrivateScreen && prefs.ShowPublicIp;
        From.ItemsSource=To.ItemsSource=Enumerable.Range(0,24).Select(i=>$"{i:00}:00").ToArray();
        if(shield!=null)
        {
            var rules=shield.Rules;
            scheduled=rules.ScheduledApp;
            From.SelectedIndex=Math.Clamp(rules.From,0,23);
            To.SelectedIndex=Math.Clamp(rules.To,0,23);
            Tracking.IsChecked=rules.Extended;Phishing.IsChecked=rules.Phishing;
            for(int i=0;i<4;i++)((CheckBox)Family.Children[i]).IsChecked=(rules.Family & (1<<i))!=0;
            Journal.IsChecked=shield.Stats.Journal && !prefs.PrivateScreen;
            Journal.IsEnabled=!prefs.PrivateScreen;
        }
        else{Safety.IsEnabled=false;GuardLabel.Text="Щит недоступен";}
        Offers.IsChecked=Options.Offers;Quiet.IsChecked=Options.Quiet;Priority.IsChecked=Options.Priority;Overlay.IsChecked=Options.Overlay;
        ShowWidget.IsChecked=Options.Widget;OpacitySlider.Value=Options.Opacity;Zoom.Value=Options.Scale;Alerts.IsChecked=Options.Alerts;
        Install.IsEnabled=SecureUpdate.Available;
        Install.IsChecked=Options.AutoInstall && Install.IsEnabled;
        Signing.Text=Install.IsEnabled?"Загрузка с GitHub. Автоустановка только при совпадении проверенной подписи издателя.":"Автоустановка недоступна. Нужна подписанная сборка, установленная в Program Files.";
        custom=Options.Game;background=Options.Background;
        BuildTools(home);
        ready=true;
        Select(initial);
        Loaded+=(_,_)=>{Refresh();timer.Start();};
        timer.Tick+=(_,_)=>Refresh();
        Closing+=(_,e)=>{if(busy)e.Cancel=true;};
        Closed+=(_,_)=>{timer.Stop();stop.Cancel();sampler?.Dispose();};
    }
    internal void Select(int index)
    {
        if(busy)return;
        Status.Text="";
        tab=index;
        Scroll.ScrollToTop();
        for(int i=0;i<Pages.Children.Count;i++)
        {
            Pages.Children[i].Visibility=tab==i?Visibility.Visible:Visibility.Collapsed;
            ((Button)Navigation.Children[i]).Style=tab==i?(Style)FindResource("ActionButton"):(Style)FindResource(typeof(Button));
        }
        if(IsLoaded)((Button)Navigation.Children[index]).BringIntoView();
        if(index>=0 && index<Pages.Children.Count && SystemParameters.ClientAreaAnimation)
            Pages.Children[index].BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.4,1,TimeSpan.FromMilliseconds(180)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
        if(tab!=3){sampler?.Dispose();sampler=null;}
        if(tab==0)DrawMonth();
        if(tab==2 && shield!=null && !shield.Stats.Journal)Events.Visibility=Visibility.Collapsed;
        Refresh();
    }
    private void Refresh()
    {
        if(Navigation.Children.Count>12)
        {
            var firewall=(Button)Navigation.Children[12];
            var count=prefs.PrivateScreen || !Options.AskApps?0:Requests.Count;
            firewall.Content=Labels.T("Сетевой экран")+(count==0?"":"  ·  "+count);
        }
        RefreshTools();
        if(tab==1)
        {
            Isp.Text=prefs.PrivateScreen?"Сведения о сети скрыты":"Провайдер · "+ProviderName();
            Resolvers.Text=prefs.PrivateScreen?"":"DNS Windows · "+ledger.Dns;
            Addresses.Text=prefs.PrivateScreen || !prefs.ShowPublicIp?"":string.Join("\n",ledger.Changes.Select(c=>$"{c.At:dd.MM HH:mm}    {c.Address}    {c.Provider}"));
            if(!Networks.IsKeyboardFocusWithin && !Cap.IsKeyboardFocusWithin)
            {
                var old=Networks.SelectedItem as NetworkMonth;
                var list=ledger.Networks.Where(x=>x.Key==ledger.Month && !prefs.PrivateScreen).ToArray();
                Networks.ItemsSource=list;
                Networks.SelectedItem=list.FirstOrDefault(x=>x.Name==old?.Name && x.Kind==old?.Kind);
            }
            Networks.Visibility=Networks.Items.Count==0?Visibility.Collapsed:Visibility.Visible;
            DrawQuality();
        }
        if(tab==2 && shield!=null)
        {
            GuardLabel.Text=shield.Until is {} until?$"Пауза до {until.LocalDateTime:HH:mm:ss}":shield.Active?$"Щит включён   ·   {shield.Count:N0} доменов":"Щит выключен";
            foreach(Button b in Pauses.Children)b.IsEnabled=!shield.Busy && (b==Resume?shield.Paused:shield.Active && shield.Rules.Family==0 && shield.Rules.ScheduledApp.Length==0);
            FamilyFile.Text=(scheduled==""?"Приложение не выбрано":scheduled)+(FamilyRules?.Applied.Length>0?"   ·   Ограничение действует":"")+"  "+FamilyRules?.Error;
            Threat.Text=(shield.Rules.Phishing?shield.ThreatStatus+"   ":"")+shield.Warning;
            Events.Visibility=shield.Stats.Journal && !prefs.PrivateScreen?Visibility.Visible:Visibility.Collapsed;
            if(!Events.IsKeyboardFocusWithin)
            {
                var selected=Events.SelectedItem;
                Events.ItemsSource=prefs.PrivateScreen?null:shield.Stats.Events;
                Events.SelectedItem=selected;
            }
        }
        if(tab==3)
        {
            var text=BackgroundUsage();
            BackUsage.Text=text==""?"Ожидаем данные о загрузках…":text;
            if(IsLoaded && !sampling && Environment.TickCount64>=readAt)ReadResources();
        }
        if(tab==4)
        {
            var found=Suggestion();
            GameTitle.Text=game.Active!=null?(Labels.English?"Playing · ":"Идёт игра · ")+game.Active.Name:found!=null?(Labels.English?"Detected · ":"Обнаружена игра · ")+found.Name:Labels.T("Ожидаем запуска игры");
            Play.Content=Labels.T(game.Active!=null?"Завершить режим":"Включить режим");
            Play.IsEnabled=!game.Busy && (game.Active!=null || found!=null);
            Custom.Text=custom==""?Labels.T("Автоматическое распознавание"):custom;
            BackgroundFile.Text=background==""?Labels.T("Фоновые программы без ограничений"):background;
            if(game.Error!="")Status.Text=game.Error;
        }
    }
    private async void ReadResources()
    {
        sampling=true;readAt=Environment.TickCount64+3900;
        var worker=sampler??=new();
        try
        {
            var values=await Task.Run(worker.Read);
            if(!stop.IsCancellationRequested && sampler==worker)ResourcesGrid.ItemsSource=values;
        }
        catch(Exception ex){Status.Text=ex.Message;}
        finally{sampling=false;}
    }
    private void DrawMonth()
    {
        var now=DateTime.Today;
        var target=new DateOnly(now.Year,now.Month,1).AddMonths(Month.SelectedIndex==1?-1:0);
        if(target==month)return;
        month=target;
        poster=MonthlyPoster.Render(rows,month,shield?.Stats.Ads(month)??0);
        Poster.Child=new Image{Source=poster,Width=1280,Height=580};
    }
    private void MonthChanged(object sender,SelectionChangedEventArgs e){if(ready)DrawMonth();}
    private void Export_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new SaveFileDialog{Filter="Изображение PNG|*.png",FileName=$"ByteDozor-{month:yyyy-MM}.png"};
        if(dialog.ShowDialog(this)!=true)return;
        try{MonthlyPoster.Save(dialog.FileName,poster!);Status.Text="Отчёт сохранён · "+dialog.FileName;}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    private void DrawQuality()
    {
        var now=DateTimeOffset.Now;
        int days=Period.SelectedIndex switch{1=>7,2=>30,_=>1};
        var start=now.AddDays(-days);
        int count=days==1?24:days==7?28:30;
        var list=monitor.Samples.Where(x=>x.At>=start && x.At<=now).ToArray();
        var lost=Insights.Outages(list,monitor.Minutes);
        Probes.Content=monitor.Minutes==0?"Включить проверки каждые 5 мин":"Отключить проверки";
        Uptime.Text=list.Length==0?monitor.Latest?.ToString()??"Для графика включите регулярные проверки.":$"Ответы {list.Count(Insights.Success)*100d/list.Length:N1}% из {list.Length}   ·   Эпизодов без ответа {lost.Count}   ·   Оценка длительности {lost.Minutes} мин";
        Chart.Children.Clear();
        var groups=list.ToLookup(x=>Math.Min(count-1,(int)((x.At-start).TotalDays/days*count)));
        for(int i=0;i<count;i++)
        {
            var set=groups[i].ToArray();
            var ok=set.Count(Insights.Success);
            var time=start.AddDays(i*days/(double)count);
            var bar=new Border{Margin=new Thickness(2,0,2,0),CornerRadius=new CornerRadius(3),Background=(Brush)FindResource(set.Length==0?"Line":"Amber"),ToolTip=$"{time:dd.MM HH:mm} · ответов {ok} из {set.Length}"};
            if(set.Length!=0)bar.Child=new Border{Height=95d*ok/set.Length,VerticalAlignment=VerticalAlignment.Bottom,Background=(Brush)FindResource("Mint"),CornerRadius=new CornerRadius(3)};
            Chart.Children.Add(bar);
        }
    }
    private void RangeChanged(object sender,SelectionChangedEventArgs e){if(ready)DrawQuality();}
    private bool Confirm(string text)=>MessageBox.Show(this,text,"БайтДозор",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    private void Save(){Paths.Write(paths.Settings,prefs);Changed();Status.Text=Labels.T("Настройки сохранены.");}
    private async Task Work(Func<Task> job)
    {
        if(busy)return;
        busy=true;Pages.IsEnabled=false;Status.Text=Labels.T("Подождите…");
        try{await job();if(Status.Text==Labels.T("Подождите…"))Status.Text=Labels.T("Готово.");}
        catch(Exception ex){Status.Text=ex.GetBaseException().Message;}
        finally{busy=false;Pages.IsEnabled=true;Refresh();}
    }
    private void History_Click(object sender,RoutedEventArgs e)
    {
        if(Remember.IsChecked==true && !Confirm("Запрашивать адрес через api.ipgeo.ru каждые 15 минут при работающей программе и хранить до 100 смен за 30 дней на компьютере?")){Remember.IsChecked=false;return;}
        try{Options.History=Remember.IsChecked==true;Save();}catch(Exception ex){Status.Text=ex.Message;}
    }
    private void Clear_Click(object sender,RoutedEventArgs e)
    {
        if(!Confirm("Удалить историю внешних IP с компьютера?"))return;
        try{ledger.Forget();Refresh();}catch(Exception ex){Status.Text=ex.Message;}
    }
    private void Probe_Click(object sender,RoutedEventArgs e)
    {
        if(monitor.Minutes==0 && !Confirm("Проверять yandex.ru каждые 5 минут при активном сборе и хранить результаты локально 30 дней? Сервер увидит ваш IP."))return;
        try{prefs.ProbeMinutes=monitor.Minutes==0?5:0;Save();monitor.Schedule(prefs.ProbeMinutes);DrawQuality();}catch(Exception ex){Status.Text=ex.Message;}
    }
    private async void Run_Click(object sender,RoutedEventArgs e)=>await Work(()=>monitor.Run(token:stop.Token));
    private void NetworkChanged(object sender,SelectionChangedEventArgs e){if(Networks.SelectedItem is NetworkMonth n)Cap.Text=n.Limit.ToString();}
    private void Cap_Click(object sender,RoutedEventArgs e)
    {
        if(Networks.SelectedItem is not NetworkMonth n || !decimal.TryParse(Cap.Text,out var gb)){Status.Text="Выберите сеть и укажите лимит в ГБ.";return;}
        try{ledger.Limit(n,gb);Status.Text="Лимит обновлён.";Refresh();}catch(Exception ex){Status.Text=ex.Message;}
    }
    private async void Pause_Click(object sender,RoutedEventArgs e)
    {
        int minutes=int.Parse((string)((Button)sender).Tag);
        await Work(()=>minutes==0?shield!.Resume():shield!.Pause(minutes));
    }
    private async void Protect_Click(object sender,RoutedEventArgs e)
    {
        if(shield==null || shield.Paused){Status.Text="Сначала возобновите защиту.";return;}
        if(!Confirm("Включить Щит через локальный сценарий прокси Windows для текущего пользователя? Исключения сохранятся. Для антифишинга загрузится база с GitHub."+(scheduled==""?"":"\nПо расписанию будет включаться временное правило брандмауэра для "+scheduled)))return;
        var mask=0;
        for(int i=0;i<4;i++)if(((CheckBox)Family.Children[i]).IsChecked==true)mask|=1<<i;
        await Work(async ()=>{
            await shield.Change(shield.Rules with{Extended=Tracking.IsChecked==true,Phishing=Phishing.IsChecked==true,Family=mask,ScheduledApp=scheduled,From=From.SelectedIndex,To=To.SelectedIndex},true);
            if(FamilyRules!=null)await FamilyRules.Sync(FamilyAccess.Target(shield,DateTime.Now.Hour),true);
            if(shield.Rules.Phishing)_=shield.UpdateThreats(CancellationToken.None);
        });
    }
    private void Journal_Click(object sender,RoutedEventArgs e){if(shield!=null)shield.Stats.Journal=Journal.IsChecked==true;Refresh();}
    private async void Allow_Click(object sender,RoutedEventArgs e)
    {
        if(shield==null || !shield.Active || Events.SelectedItem is not BlockEvent item){Status.Text="Выберите заблокированный домен при активном Щите.";return;}
        if(!Confirm("Разрешить "+item.Domain+" во встроенном фильтре?"))return;
        await Work(()=>shield.Change(shield.Rules with{Allow=ShieldRules.Parse(string.Join("\n",shield.Rules.Allow.Append(item.Domain))),Deny=shield.Rules.Deny.Except([item.Domain]).ToArray()},true));
    }
    private void Pick_Click(object sender,RoutedEventArgs e)
    {
        var mode=(string)((Button)sender).Tag;
        if(mode=="reset")custom="";
        else if(mode=="clear")background="";
        else if(mode=="unset")scheduled="";
        else
        {
            var picker=new OpenFileDialog{Filter="Программа Windows|*.exe",CheckFileExists=true};
            if(picker.ShowDialog(this)!=true)return;
            try{Bandwidth.Command(picker.FileName,0,2,false);}catch(Exception ex){Status.Text=ex.Message;return;}
            if(mode=="game")custom=picker.FileName;else if(mode=="family")scheduled=picker.FileName;else background=picker.FileName;
        }
        Refresh();
    }
    private void Apply()
    {
        if(tab==4)
        {
            var oldGame=(Options.Game,Options.Background,Options.Overlay,Options.Quiet,Options.Offers,Options.Priority);
            Options.Game=custom;Options.Background=background;Options.Overlay=Overlay.IsChecked==true || streamGame.IsChecked==true;
            Options.Quiet=Quiet.IsChecked==true || streamGame.IsChecked==true;Options.Offers=Offers.IsChecked==true;Options.Priority=Priority.IsChecked==true;
            try{SaveProfile();}
            catch{(Options.Game,Options.Background,Options.Overlay,Options.Quiet,Options.Offers,Options.Priority)=oldGame;throw;}
        }
        else
        {
            Options.Widget=ShowWidget.IsChecked==true;Options.Opacity=OpacitySlider.Value;Options.Scale=Zoom.Value;
            Options.Alerts=Alerts.IsChecked==true;Options.AutoInstall=Install.IsEnabled && Install.IsChecked==true;
            if(Options.AutoInstall)prefs.CheckUpdates=true;
        }
        Save();
    }
    private void Save_Click(object sender,RoutedEventArgs e){try{Apply();}catch(Exception ex){Status.Text=ex.Message;}}
    private async void Play_Click(object sender,RoutedEventArgs e)
    {
        if(game.Active!=null){await Work(EndGame);return;}
        if(Suggestion() is not {} app)return;
        if(!Confirm("Включить режим для "+app.Path+" до выхода из игры?"+
            (Priority.IsChecked==true?"\nБудет добавлено временное правило QoS.":"")+
            (background.Length>0?"\nВременно ограничить интернет через брандмауэр для "+background:"")))return;
        await Work(async ()=>{Apply();await game.Start(app,Options);Changed();Status.Text="Игровой режим включён.";});
    }
}
