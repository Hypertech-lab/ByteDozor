using System.Windows;

namespace ByteDozor.Windows;

internal partial class WatchWindow
{
    private Shield? guard;
    private void InitializeShield(Shield? current)
    {
        guard=current;
        ShieldTab.IsEnabled=current!=null;
        if(current==null)return;
        ShieldAllow.Text=string.Join(Environment.NewLine,current.Rules.Allow);
        ShieldDeny.Text=string.Join(Environment.NewLine,current.Rules.Deny);
        ShieldAuto.IsChecked=current.Rules.Auto;
        ShieldAdLists.IsChecked=current.Rules.AdLists;
        ShieldMessage.Text=current.Warning+" "+current.BrowserStatus;
    }
    private void DrawShield()
    {
        if(guard==null)return;
        var stats=guard.Stats.Totals(DateOnly.FromDateTime(DateTime.Today));
        ShieldTitle.Text=guard.Paused?"Щит на паузе":guard.Active?"Щит включён":"Щит выключен";
        ShieldSubtitle.Text=guard.Active?"Локальный фильтр для браузеров · без расширений и подмены сертификатов":"Встроенный фильтр через автоматический прокси Windows";
        RemoveOld.Visibility=guard.Legacy?Visibility.Visible:Visibility.Collapsed;
        if(guard.Legacy)ShieldSubtitle.Text+=". Обнаружены старые правила hosts.";
        ShieldToggle.Content=guard.Active?"Отключить защиту":"Включить защиту";
        ShieldToggle.IsEnabled=ShieldSave.IsEnabled=ShieldUpdate.IsEnabled=!guard.Busy && !guard.Paused;
        if(guard.Paused)ShieldSubtitle.Text="Управление паузой в разделе «Центр → Защита».";
        ShieldToday.Text=stats.Today.Total.ToString("N0");
        ShieldMonth.Text=stats.Month.ToString("N0");
        ShieldTracking.Text=stats.Today.Trackers.ToString("N0");
        ShieldRuleLabel.Text=guard.Active?"Активных доменов":"Доменов в базе";
        ShieldRulesCount.Text=guard.Count.ToString("N0");
        ShieldNote.Text=$"{guard.ObserverStatus}    ·    Реклама и прочее за день ≈ {stats.Today.Ads:N0}. Учитываются отклонённые запросы браузеров. Категории приблизительные.";
        ShieldSource.Text=guard.Busy?"Подождите…":guard.Updated is {} date?$"Обновлено {date.LocalDateTime:dd.MM.yyyy HH:mm}":"Встроенные списки";
    }
    private ShieldRules ReadShieldInputs()=>guard!.Rules with{Allow=ShieldRules.Parse(ShieldAllow.Text),Deny=ShieldRules.Parse(ShieldDeny.Text),AdLists=ShieldAdLists.IsChecked==true,Auto=ShieldAuto.IsChecked==true};
    private async Task ApplyShield(bool toggle)
    {
        var current=guard;
        if(current==null || current.Busy)return;
        await Manage(async ()=>
        {
            bool enable=toggle?!current.Active:current.Active;
            var rules=toggle && !enable?null:ReadShieldInputs();
            if(enable)
            {
                string update=rules!.Auto?"Автообновление будет загружать базы рекламы с bytedozor.ru и применять изменения раз в сутки.":"Автообновление выключено.";
                if(!Confirm("Включить встроенный фильтр для текущего пользователя?\n\nПока БайтДозор работает, локальный сценарий прокси Windows направляет запросы из списка блокировки в Щит. Разрешённые сайты открываются напрямую. Файл hosts и DNS не меняются.\n\n"+update))
                {ShieldMessage.Text="Изменения отменены.";return;}
            }
            await current.Change(rules,enable);
            if(rules!=null)InitializeShield(current);
            ShieldResult.Text="";
            ShieldMessage.Text=enable?"Правила применены. Для очистки кэша браузера может потребоваться его перезапуск.":
                toggle?"Локальный фильтр отключён.":"Настройки сохранены. Защита остаётся выключенной.";
        },ShieldMessage);
        DrawShield();
    }
    private async void RemoveOld_Click(object sender,RoutedEventArgs e)
    {
        if(guard==null || !guard.Legacy || !Confirm("Удалить только прежний блок БайтДозора из файла hosts для всех пользователей Windows? Встроенный фильтр работает отдельно."))return;
        await Manage(async ()=>{await guard.RemoveLegacy();ShieldMessage.Text="Старые правила сняты.";},ShieldMessage);
        DrawShield();
    }
    private async void ShieldToggle_Click(object sender,RoutedEventArgs e)=>await ApplyShield(true);
    private async void ShieldSave_Click(object sender,RoutedEventArgs e)=>await ApplyShield(false);
    private async void ShieldUpdate_Click(object sender,RoutedEventArgs e)
    {
        if(guard==null || guard.Busy || !Confirm("Загрузить базы рекламы с bytedozor.ru? Сервер увидит IP подключения. При активном Щите новые правила будут применены сразу с сохранёнными исключениями."))return;
        await Manage(async ()=>
        {
            await guard.Refresh(stop.Token);
            ShieldResult.Text="";
            ShieldMessage.Text="База обновлена. Используются сохранённые списки доменов.";
        },ShieldMessage);
        DrawShield();
    }
    private void ShieldCheck_Click(object sender,RoutedEventArgs e)
    {
        try{ShieldResult.Text=guard?.Explain(ShieldDomain.Text)??"Щит недоступен";}
        catch(Exception ex){ShieldResult.Text=ex.Message;}
    }
}
