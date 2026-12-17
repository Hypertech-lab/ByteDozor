using System.Globalization;
using System.Text.Json;
using System.Windows;

namespace ByteDozor.Windows;

internal partial class OptionsWindow : Window
{
    private readonly string? app;
    private readonly Paths paths;
    public Preferences Value { get; }
    private bool working;
    internal OptionsWindow(Preferences current,string? app,Paths paths)
    {
        InitializeComponent();
        TitleBar.Attach(this);
        MaxHeight=Math.Min(MaxHeight,SystemParameters.WorkArea.Height);
        this.paths=paths;
        this.app=app;
        Value=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(current))!;
        Common.Visibility=app==null?Visibility.Visible:Visibility.Collapsed;
        Individual.Visibility=app!=null?Visibility.Visible:Visibility.Collapsed;
        StartBox.Text=current.StartDay.ToString();
        Price.Text=current.PricePerGb.ToString(CultureInfo.CurrentCulture);
        Appearance.SelectedIndex=Math.Clamp(current.Theme,0,2);
        Updates.IsChecked=current.CheckUpdates;
        Morning.IsChecked=current.Morning;
        Speed.IsChecked=current.TraySpeed;
        Private.IsChecked=current.PrivateScreen;
        ToTray.IsChecked=current.CloseToTray;
        RouteAlerts.IsChecked=current.RouteAlerts;
        ShowPublicIp.IsChecked=current.ShowPublicIp;
        Location.Text=app??paths.Root;
        if(app!=null)
        {
            Heading.Text=Path.GetFileName(app);
            Clear.Content="Снять правила для этого EXE";
            Allow.IsChecked=current.Exceptions.Contains(app);
        }
        LimitBox.Text=(app==null?current.Limit:current.AppLimits.GetValueOrDefault(app)).ToString(CultureInfo.CurrentCulture);
        Closing+=(_,e)=>e.Cancel=working;
    }
    private void Save_Click(object sender,RoutedEventArgs e)
    {
        if(!decimal.TryParse(LimitBox.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var gb) ||
            gb<0 || gb>1000000 || (gb>0 && gb<0.000001m) ||
            !int.TryParse(StartBox.Text,out var day) || day is <1 or >28)
        { Warning.Text="Проверьте лимит (0–1 000 000 ГБ) и день начала периода.";return; }
        if(app==null)
        {
            if(!decimal.TryParse(Price.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var price)
                || price<0 || price>1000000)
            {Warning.Text="Укажите цену одного ГБ от 0 до 1 000 000 ₽.";return;}
            Value.PricePerGb=price;
            Value.Theme=Appearance.SelectedIndex;
            Value.CheckUpdates=Updates.IsChecked==true;
            if(!Value.CheckUpdates)Value.Plus.AutoInstall=false;
            Value.Morning=Morning.IsChecked==true;
            Value.PrivateScreen=Private.IsChecked==true;
            Value.TraySpeed=Speed.IsChecked==true;
            Value.Limit=gb;
            Value.StartDay=day;
            Value.CloseToTray=ToTray.IsChecked==true;
            Value.RouteAlerts=RouteAlerts.IsChecked==true;
            Value.ShowPublicIp=ShowPublicIp.IsChecked==true;
        }
        else
        {
            if(gb==0) Value.AppLimits.Remove(app); else Value.AppLimits[app]=gb;
            if(Allow.IsChecked==true)
            {
                if(!Value.Exceptions.Contains(app))
                {
                    if(!Confirm("Снять все ограничения БайтДозор для "+app+" и добавить программу в исключения?")) return;
                    try {AccessRules.Remove(app);} catch(Exception ex) {Fail(ex);return;}
                }
                Value.Exceptions.Add(app);
            }
            else Value.Exceptions.Remove(app);
        }
        DialogResult=true;
    }
    private bool Confirm(string message)=>MessageBox.Show(this,message,"БайтДозор · Брандмауэр Windows",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    private void Fail(Exception ex) { paths.Log("Правила",ex);Warning.Text=ex.GetBaseException().Message; }
    private async Task Work(Func<Task> action)
    {
        if(working) return;
        working=true; IsEnabled=false;
        Warning.Text="Подождите…";
        try { await action(); Warning.Text=""; }
        catch(Exception ex) {Fail(ex);}
        finally { working=false; IsEnabled=true; }
    }
    private async void Block_Click(object sender,RoutedEventArgs e)
    {
        if(app==null) return;
        if(Allow.IsChecked==true || Value.Exceptions.Contains(app))
        { Warning.Text="Программа в исключениях. Сначала снимите отметку и сохраните настройки.";return; }
        await Work(async ()=>
        {
            var batches=await Task.Run(()=>AccessRules.Plan(app));
            var count=batches.Sum(s=>s.Count(c=>c==',')+1);
            RuleText.Text=$"Предпросмотр · {count:N0} диапазонов, {batches.Length} правил";
            if(!Confirm($"Заблокировать исходящие подключения к зарубежным IP?\n{app}\n{RuleText.Text}\n\nБудут заменены только правила БайтДозор для этого EXE. Действие сразу вступит в силу. Возможны перебои в работе программы. Снять правила можно здесь же.")) return;
            await Task.Run(()=>AccessRules.Apply(app,batches));
            RuleText.Text="Правила добавлены. Для отмены нажмите «Снять правила».";
        });
    }
    private async void Clear_Click(object sender,RoutedEventArgs e)
    {
        if(!Confirm(app==null?"Удалить все правила БайтДозор для всех приложений?":"Снять ограничения БайтДозор для "+app+"?")) return;
        await Work(async ()=>{await Task.Run(()=>AccessRules.Remove(app));RuleText.Text="Ограничения сняты.";});
    }
    private async void List_Click(object sender,RoutedEventArgs e)
    {
        await Work(async ()=>
        {
            var apps=await Task.Run(AccessRules.Applications);
            RuleText.Text=app==null?(apps.Length==0?"Нет правил":string.Join("\n",apps)):
                apps.Contains(app,StringComparer.OrdinalIgnoreCase)?"Правило установлено":"Нет правил для этого EXE";
            RuleText.ToolTip=RuleText.Text;
        });
    }
}
