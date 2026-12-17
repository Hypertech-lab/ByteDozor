using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ByteDozor.Core;
using Forms=System.Windows.Forms;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

public partial class MainWindow : Window
{
    private readonly Paths paths = new();
    private readonly DispatcherTimer timer = new() { Interval=TimeSpan.FromSeconds(2) };
    private readonly CancellationTokenSource closing = new();
    private readonly Forms.NotifyIcon tray = new();
    private System.Drawing.Icon? trayIcon;
    private bool collecting, animating;
    private MonitorEngine? engine;
    private Preferences settings = new();
    private bool ready, exiting, busy, retry;
    private TrafficRow[] visibleRows=[];
    private int revision;
    private (int,int,long,DateOnly)? last;
    private readonly Dictionary<string,ImageSource?> icons=new(StringComparer.OrdinalIgnoreCase);
    private sealed record AppView(string App,string Exe,long Russia,long Foreign,long Local,long Unknown,long Total,ImageSource? Icon);
    private sealed record CountryUsage(string Country,long Sent,long Received);
    public MainWindow()
    {
        InitializeComponent();
        VersionLabel.Text="БайтДозор "+ReleaseCheck.Current;
        TitleBar.Attach(this);
        Dashboard.SizeChanged+=(_,_)=>AdaptSpacing();
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
        ToggleButton.IsEnabled=AppButton.IsEnabled=false;
        timer.Tick+=async (_,_)=>await RefreshAsync();
        Loaded+=OnLoad;
        IsVisibleChanged+=(_,_)=>{UpdateLogo(); RefreshConnection();};
        StateChanged+=(_,_)=>{UpdateLogo(); RefreshConnection();};
        Closing+=OnClose;
    }
    private void AdaptSpacing()
    {
        bool compact=settings.Plus.Compact || Dashboard.ActualHeight<710;
        TopBar.Margin=Metrics.Margin=Summary.Margin=new Thickness(0,0,0,compact?6:16);
        Filters.Margin=new Thickness(0,0,0,compact?6:12);
        Footnote.Margin=new Thickness(0,compact?6:12,0,0);
        foreach(System.Windows.Controls.Border card in Metrics.Children)
            card.Padding=new Thickness(14,compact?7:14,14,compact?7:14);
    }
    internal static System.Drawing.Icon LoadTrayIcon(int size)
    {
        var uri=new Uri("pack://application:,,,/ByteDozor;component/Assets/ByteDozor.ico");
        using var stream=Application.GetResourceStream(uri).Stream;
        using var icon=new System.Drawing.Icon(stream,size,size);
        return (System.Drawing.Icon)icon.Clone();
    }
    private void UpdateLogo()
    {
        bool run=collecting && IsVisible && WindowState!=WindowState.Minimized
            && SystemParameters.ClientAreaAnimation && !closing.IsCancellationRequested;
        if(run==animating) return;
        var watch=(Storyboard)FindResource("Watch");
        if(run) watch.Begin(this,true);
        else watch.Remove(this);
        animating=run;
    }
    private async void OnLoad(object sender,RoutedEventArgs e)
    {
        Loaded-=OnLoad;
        try
        {
            await Task.Run(()=>{
                if(!paths.ServiceMode)paths.PreservePreviousVersion(Paths.InProgramFiles?Path.Combine(WindowsProxy.UserRoot,"shield.json"):null);
                paths.LoadHistory();
            });
            if(closing.IsCancellationRequested) return;
            settings=ReadPreferences();
            connections.Quality.Start(paths,settings.ProbeMinutes);
            InitFeatures();
            try
            {
                var guard=Shield.Desktop();
                await Task.Run(guard.Load);
                if(closing.IsCancellationRequested){guard.Dispose();return;}
                shield=guard;
                ShieldButton.IsEnabled=true;
            }
            catch(Exception ex){paths.Log("Щит",ex);ShieldBrief.Text="Недоступен";}
            Palette.Use(ThemeIndex());
            trayIcon=LoadTrayIcon(Forms.SystemInformation.SmallIconSize.Width);
            tray.Icon=trayIcon;
            tray.Text="БайтДозор";
            tray.DoubleClick+=(_,_)=>Restore();
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("Открыть БайтДозор",null,(_,_)=>Restore());
            menu.Items.Add("Центр управления",null,(_,_)=>{Restore();OpenCenter();});
            menu.Items.Add("Показать или скрыть виджет",null,(_,_)=>ToggleWidget());
            menu.Items.Add(paths.ServiceMode?"Закрыть окно":"Выход",null,(_,_)=>{exiting=true;Close();});
            tray.ContextMenuStrip=menu;
            tray.Visible=true;
            if(!paths.ServiceMode)
            {
                engine=new(paths,false);
                engine.Start();
            }
            ready=true;
            CheckButton.IsEnabled=ToggleButton.IsEnabled=true;
            timer.Start();
            if(Environment.GetCommandLineArgs().Contains("--tray")) Hide();
            NetworkChange.NetworkAddressChanged+=NetworkChanged;
            if(settings.CheckUpdates) _=CheckForUpdateAsync();
            RefreshConnection();
            await RefreshAsync();
        }
        catch(Exception ex) { Error("Запуск",ex); StatusText.Text="Ошибка запуска. Проверьте журнал."; }
    }
    private void Error(string title,Exception ex)
    {
        paths.Log(title,ex);
        if(!closing.IsCancellationRequested) MessageBox.Show(this,ex.GetBaseException().Message+"\n"+paths.LogFile,title,MessageBoxButton.OK,MessageBoxImage.Warning);
    }
    private void Restore() { Show(); WindowState=WindowState.Normal; Activate(); revision++; }
    private void Tray_Click(object sender,RoutedEventArgs e) { if(tray.Visible) Hide(); }
    private void OnClose(object? sender,CancelEventArgs e)
    {
        if(!exiting && settings.CloseToTray && tray.Visible && ready) {e.Cancel=true; Hide();return;}
        if(DelayClosing(e))return;
        companion?.Close();
        widget?.Close();
        try{ledger?.Save();}catch(Exception ex){paths.Log("Сети",ex);}
        live?.Close();
        timer.Stop();
        NetworkChange.NetworkAddressChanged-=NetworkChanged;
        closing.Cancel();
        shield?.Dispose();
        connections.Quality.Cancel();
        UpdateLogo();
        tray.Visible=false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
        miniIcon?.Dispose();
        trayIcon?.Dispose();
        try { engine?.Dispose(); } catch(Exception ex) {paths.Log("Завершение",ex);MessageBox.Show(ex.Message,"Ошибка завершения");}
    }
    private void Toggle_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(File.Exists(paths.Pause)) File.Delete(paths.Pause);
            else
            {
                File.WriteAllText(paths.Pause,"paused");
                connections.Quality.Tick(false,DateTimeOffset.UtcNow);
            }
            ToggleButton.Content=Labels.T(File.Exists(paths.Pause)?"Запустить":"Остановить");
            StatusText.Text="Изменение режима…";
        }
        catch(Exception ex){Error("Смена режима",ex);}
    }
    private async void Filters_Changed(object sender,RoutedEventArgs e)
    {
        revision++;
        await RefreshAsync();
    }
    private async Task RefreshAsync()
    {
        if(!ready || closing.IsCancellationRequested) return;
        if(busy) {retry=true;return;}
        busy=true;
        try
        {
            var state=ReadMonitorState();
            bool stale=state==null || (DateTime.UtcNow-state.Utc).TotalSeconds>15;
            collecting=!stale && state?.Status=="Сбор трафика";
            StatusDot.Fill=collecting?Mint:Amber;
            UpdateLogo();
            StatusText.Text=(paths.ServiceMode?"Служба  ·  ":"")+(stale?(paths.ServiceMode?"Нет связи со службой":state?.Status??"Инициализация…"):state!.Status);
            StatusText.Text=Labels.T(StatusText.Text);
            StatusText.ToolTip=StatusText.Text;
            ToggleButton.Content=Labels.T(File.Exists(paths.Pause)?"Запустить":"Остановить");
            GeoText.Text=state?.Geo??"Загрузка базы стран…";
            HintText.Text=state?.Problem??"Нажмите столбец графика, чтобы разобрать расход. Меню программы открывается по «…».";
            HintText.Foreground=state?.Problem==null?(Brush)FindResource("Secondary"):Amber;
            if(Labels.English && state?.Problem==null)HintText.Text="Select a bar to review usage. Use … for app actions.";
            CountText.Text=Labels.English?$"Events {state?.Events??0:N0}   ·   Errors {state?.Errors??0:N0}   ·   Lost {state?.Lost??0:N0}":$"Событий {state?.Events??0:N0}   ·   Ошибок {state?.Errors??0:N0}   ·   Потеряно {state?.Lost??0:N0}";
            live?.Sample(collecting ? state : null);
            connections.Read(collecting ? state : null);
            connections.Quality.Tick(collecting && !File.Exists(paths.Pause),DateTimeOffset.UtcNow);
            if(shield!=null)
            {
                shield.Tick(closing.Token,opening);
                var daily=shield.Stats.Totals(DateOnly.FromDateTime(DateTime.Today)).Today;
                ShieldBrief.Text=shield.Paused?"Пауза":shield.Active?$"Включён  ·  {daily.Total:N0} за день":shield.Warning!=""?"Проверить":"Выключен";
                ShieldButton.ToolTip=shield.Warning!=""?shield.Warning:"Встроенный фильтр браузеров";
                if(Labels.English)ShieldBrief.Text=shield.Active?$"On  ·  {daily.Total:N0} today":Labels.T(ShieldBrief.Text);
                ShieldBrief.Foreground=shield.Active?Mint:(Brush)FindResource("Secondary");
            }
            PulseFeatures(collecting?state:null);
            tray.Text=settings.TraySpeed && collecting ? $"БайтДозор   ↓ {Format(state!.Down)}/с   ↑ {Format(state.Up)}/с":"БайтДозор";
            TransferText.Text=stale?"—":$"↓ {Format(state!.Down)}/с    ↑ {Format(state.Up)}/с";
            var now=DateTime.Now;
            var today=DateOnly.FromDateTime(now);
            int period=PeriodBox.SelectedIndex;
            var key=(revision,period,state?.Events??0,today);
            if(!settings.RouteAlerts) { watchRoutes=null; checkRoutesAt=0; }
            bool check=settings.RouteAlerts && collecting && Environment.TickCount64>=checkRoutesAt;
            if(last==key && now.Minute==lastMinute && !check) return;
            var routeStart=watchRoutes?.LastDay is {} seen && seen<=today && seen>=today.AddDays(-30)
                ? seen : today.AddDays(-30);
            bool morning=settings.Morning && now.Hour>=7 && settings.NightShown!=today.ToString("yyyy-MM-dd");
            var cycle=Budget.PeriodStart(today,settings.StartDay);
            var (start,until)=RangeFor(period,today,cycle,customDates);
            bool hourly=start==until;
            var limits=settings.AppLimits.ToArray();
            bool draw=IsVisible && WindowState!=WindowState.Minimized;
            var result=await Task.Run(()=>
            {
                var rows=draw?paths.Store.Snapshot(start,until,hourly):Array.Empty<TrafficRow>();
                var usage=TrafficStore.GroupApps(rows);
                var used=paths.Store.ForeignSince(cycle,today);
                var apps=limits.Select(l=>(l.Key,l.Value,Used:paths.Store.ForeignSince(cycle,today,l.Key))).ToArray();
                var observed=check?paths.Store.Snapshot(routeStart,today,false):null;
                var night=morning?WatchSummary.Create(paths.Store.Snapshot(today.AddDays(-1),today),now,1,0,0):null;
                return (rows,usage,used,apps,observed,night);
            });
            if(closing.IsCancellationRequested || revision!=key.Item1) return;
            var budget=Budget.Calculate(now,settings.StartDay,result.used,settings.Limit);
            currentBudget=budget;
            ShowTaskbarBudget(budget);
            if(result.night!=null) MorningReport(today,result.night);
            if(result.observed!=null) NotifyRoutes(today,result.observed);
            Notify("*",budget);
            foreach(var entry in result.apps) Notify(entry.Key,Budget.Calculate(now,settings.StartDay,entry.Used,entry.Value));
            if(!draw) {last=null;return;}
            DrawBudget(budget);
            OwlState(collecting?state:null);
            DrawTable(result.rows,result.usage);
            DrawChart(result.rows,period,until,start);
            last=key; lastMinute=now.Minute;
        }
        catch(Exception ex) { HintText.Text=ex.Message; paths.Log("Отображение",ex); }
        finally
        {
            busy=false;
            if(retry && !closing.IsCancellationRequested){retry=false;_ = RefreshAsync();}
        }
    }
    private int lastMinute=-1;
    private void Notify(string id,Budget budget)
    {
        if(budget.Threshold==0) return;
        string code=$"{budget.Start.DayNumber}/{budget.Limit}/{budget.Threshold}";
        if(settings.Alerts.GetValueOrDefault(id)==code) return;
        settings.Alerts[id]=code;
        Paths.Write(paths.Settings,settings);
        var name=id=="*"?"Зарубежный трафик":Path.GetFileName(id);
        desk.Note("Лимиты",settings.PrivateScreen?"Лимит трафика":name,$"{budget.Threshold}% · {Format(budget.Used)} из {Format(budget.Limit)}");
        if(game.Quiet)return;
        tray.ShowBalloonTip(7000,$"{name} · {budget.Threshold}% лимита",$"Израсходовано {Format(budget.Used)} из {Format(budget.Limit)}",Forms.ToolTipIcon.Warning);
    }
    private ImageSource? IconFor(string path)
    {
        if(string.IsNullOrEmpty(path) || path.StartsWith(@"\\") || !Path.IsPathFullyQualified(path)) return null;
        if(icons.TryGetValue(path,out var cached)) return cached;
        try
        {
            if(File.Exists(path))
            {
                using var icon=System.Drawing.Icon.ExtractAssociatedIcon(path);
                if(icon!=null)
                {
                    cached=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromWidthAndHeight(20,20));
                    cached.Freeze();
                }
            }
        }
        catch(Exception) { /* A process may exit before its icon is read. */ }
        return icons[path]=cached;
    }
    private void DrawTable(TrafficRow[] rows, AppUsage[] apps)
    {
        ForeignText.Text=Format(apps.Sum(x=>x.Foreign)); RussiaText.Text=Format(apps.Sum(x=>x.Russia));
        LocalText.Text=Format(apps.Sum(x=>x.Local)); UnknownText.Text=Format(apps.Sum(x=>x.Unknown));
        TotalText.Text=Format(apps.Sum(x=>x.Total));
        var selected=AppGrid.SelectedItem as AppView;
        var filtered=apps.Where(x=>x.App.Contains(SearchBox.Text.Trim(),StringComparison.OrdinalIgnoreCase)
            && (ForeignOnly.IsChecked!=true || x.Foreign>0))
            .Select(x=>new AppView(x.App,x.Exe,x.Russia,x.Foreign,x.Local,x.Unknown,x.Total,IconFor(x.Exe))).ToArray();
        var names=filtered.Select(x=>(x.App.ToUpperInvariant(),x.Exe.ToUpperInvariant())).ToHashSet();
        visibleRows=rows.Where(r=>names.Contains((r.App.ToUpperInvariant(),r.Exe.ToUpperInvariant()))).ToArray();
        var sorts=AppGrid.Items.SortDescriptions.ToArray();
        AppGrid.ItemsSource=filtered;
        foreach(var sort in sorts) AppGrid.Items.SortDescriptions.Add(sort);
        AppGrid.SelectedItem=filtered.FirstOrDefault(x=>x.App==selected?.App && x.Exe==selected.Exe);
        UpdateDetails();
    }
    private void UpdateDetails()
    {
        var selected=AppGrid.SelectedItem as AppView;
        AppButton.IsEnabled=!string.IsNullOrWhiteSpace(selected?.Exe);
        DetailTitle.Text=selected==null?"Все видимые приложения":selected.App;
        DetailTitle.ToolTip=selected?.Exe;
        CountryGrid.ItemsSource=visibleRows.Where(r=>selected==null ||
            (r.App.Equals(selected.App,StringComparison.OrdinalIgnoreCase) && r.Exe.Equals(selected.Exe,StringComparison.OrdinalIgnoreCase)))
            .GroupBy(x=>x.Country).Select(g=>new CountryUsage(g.Key,g.Sum(x=>x.Sent),g.Sum(x=>x.Received)))
            .OrderByDescending(x=>x.Sent+x.Received).ToArray();
    }
    private void AppGrid_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    { if(ready) UpdateDetails(); }
    private void ClearSelection_Click(object sender,RoutedEventArgs e)=>AppGrid.SelectedItem=null;
}
