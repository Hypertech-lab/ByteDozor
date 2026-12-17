using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed record SettingsFile(int Schema,Preferences Preferences,ShieldRules? Guard)
{
    internal static SettingsFile Read(string file)
    {
        if(new FileInfo(file).Length>5_000_000)throw new InvalidDataException("Файл настроек слишком большой.");
        var settings=Paths.Read<SettingsFile>(file)??throw new InvalidDataException("Пустые настройки.");
        var p=settings.Preferences;
        if(settings.Schema!=1 || p?.Plus==null || p.Alerts==null || p.Exceptions==null || p.AppLimits==null || p.Profiles==null ||
           p.Limit is <0 or >1000000 || p.PricePerGb is <0 or >1000000 || p.StartDay is <1 or >28 || !LinkMonitor.Intervals.Contains(p.ProbeMinutes))
            throw new InvalidDataException("Проверьте формат и параметры файла.");
        var plus=p.Plus;
        if(plus.Order==null || plus.Schedule==null || plus.Games==null || plus.Approved==null || plus.AutoPlay==null ||
            plus.Game==null || plus.Background==null || plus.KeepDays!=0 && (plus.KeepDays<30 || plus.KeepDays>3650) ||
            plus.Schedule.Count>150 || plus.Games.Any(x=>x.Value?.Background==null) || plus.UiScale is <.85 or >1.16 ||
            plus.DayGb is <0 or >1000000 || plus.WeekGb is <0 or >1000000 || plus.MonthGb is <0 or >1000000)
            throw new InvalidDataException("Недопустимые параметры профиля.");
        foreach(var s in plus.Schedule)
        {
            if(s.From is <0 or >23 || s.To is <0 or >23)throw new InvalidDataException("Недопустимые часы.");
            Bandwidth.Command(s.Exe,0,2,true);
        }
        // Rules requiring consent must be enabled again by the owner of this PC.
        plus.AutoPlay.Clear();plus.Schedule.Clear();plus.AutoInstall=false;plus.InspectSignatures=false;
        plus.History=false;plus.Neighbors=false;plus.KeepDays=0;p.ProbeMinutes=0;p.ShowPublicIp=false;p.CheckUpdates=false;
        if(settings.Guard is not {} g)return settings;
        var allow=ShieldRules.Parse(string.Join("\n",g.Allow));
        var deny=ShieldRules.Parse(string.Join("\n",g.Deny));
        if(allow.Intersect(deny).Any() || g.Patterns.Length>200 || g.Patterns.Any(x=>!x.StartsWith("*.")) ||
            g.Sources.Length>3 || g.Imported.Length>16000 || g.Family is <0 or >15 || g.From is <0 or >23 || g.To is <0 or >23)
            throw new InvalidDataException("Некорректные настройки Щита.");
        foreach(var url in g.Sources)DomainPolicy.Validate(url);
        return settings with{Guard=g with{Allow=allow,Deny=deny,Patterns=g.Patterns.Select(DomainPolicy.Normalize).ToArray(),
            Imported=g.Imported.Select(ShieldRules.Normalize).ToArray(),Auto=false,Phishing=false,ScheduledApp="",ExtraFeeds=0}};
    }
    internal static void Backup(Paths paths,Preferences preferences,Shield? guard)
    {
        paths.Store.Save();paths.Store.Backup();
        Paths.Write(paths.Settings+".bak",preferences);
        Paths.Write(Path.Combine(paths.Root,"restore.json"),new SettingsFile(1,preferences,guard?.Rules));
    }
}
internal partial class CenterWindow
{
    internal Action<Preferences> ReplacePreferences=_=>{};
    private void ServicePage()
    {
        var days=new[]{0,30,90,180,365};
        var retention=Choice(["Без ограничения","30 дней","90 дней","180 дней","365 дней"],Array.IndexOf(days,Options.KeepDays),210);
        async Task Backup()=>await Task.Run(()=>SettingsFile.Backup(paths,prefs,shield));
        async Task Restore(string path)
        {
            var incoming=SettingsFile.Read(path);
            if(!Confirm("Заменить настройки и правила Щита из выбранного файла? Используйте только собственную копию. Будет сделана резервная копия. Расписания программ, автоигра, удаление истории, автоматические загрузки и проверки потребуется включить заново."))return;
            var prior=shield?.Rules;
            await Backup();
            if(shield!=null && incoming.Guard!=null)
            {
                if(shield.Paused)throw new InvalidOperationException("Сначала возобновите работу Щита.");
                await shield.Change(incoming.Guard,shield.Active);
            }
            try{Paths.Write(paths.Settings,incoming.Preferences);}
            catch{if(shield!=null && prior!=null)await shield.Change(prior,shield.Active);throw;}
            ReplacePreferences(incoming.Preferences);
            _=Dispatcher.BeginInvoke(new Action(Close));
        }
        var update=Btn("Проверить и обновить",async ()=>{
            if(!Confirm("Запросить выпуск на bytedozor.ru? Перед установкой будет создана копия данных. Подписанный установщик запустится при выходе."))return;
            var next=await ReleaseCheck.Fetch(stop.Token);
            if(next<=ReleaseCheck.Current){Status.Text="Установлена актуальная версия.";return;}
            await Backup();
            Status.Text=await SecureUpdate.Prepare(next,stop.Token)?"Обновление подготовлено. Выйдите из программы для установки.":"Установщик не прошёл проверку.";
        });
        update.IsEnabled=SecureUpdate.Available;
        Page(Card("Резервная копия и перенос",Hint("Копия включает базу трафика и настройки. Файл переноса содержит настройки, пути программ и списки Щита. Храните его в защищённом месте."),
            Line(Btn("Создать копию",async ()=>{await Backup();Status.Text="Сохранено в "+paths.Root;},true),Btn("Вернуть настройки",()=>Restore(Path.Combine(paths.Root,"restore.json")))),
            Line(Act("Экспорт настроек",()=>{
                var save=new SaveFileDialog{FileName="ByteDozor-settings.json",Filter="JSON|*.json"};
                if(save.ShowDialog(this)==true)Paths.Write(save.FileName,new SettingsFile(1,prefs,shield?.Rules));
            }),Btn("Импорт настроек",async ()=>{
                var open=new OpenFileDialog{Filter="JSON|*.json"};
                if(open.ShowDialog(this)==true)await Restore(open.FileName);
            }))),
            Card("Хранение истории",Hint("Поминутная статистика хранится семь дней. Срок основной истории можно ограничить. Перед первой очисткой создаётся копия."),
                Line(retention,Btn("Применить срок",async ()=>{
                    var value=days[retention.SelectedIndex];
                    if(value!=0)
                    {
                        if(!Confirm("Удалить статистику старше "+value+" дней и выполнять очистку ежедневно?"))return;
                        await Backup();await Task.Run(()=>paths.Store.Retain(DateOnly.FromDateTime(DateTime.Now),value));
                    }
                    Options.KeepDays=value;Save();
                }))),
            Card("Обновление и возврат",Hint("Версия "+ReleaseCheck.Current+(update.IsEnabled?" · доступна установка подписанных выпусков.":" · автоматическая установка недоступна в этой сборке.")),
                update,Hint("Для возврата на 0.15.0 используйте мастер ByteDozor-Rollback-0.15.0.exe из выпуска вашей версии. Сохраните настройки заранее. Новые функции не будут доступны в предыдущей версии.")));
    }
}
public partial class MainWindow
{
    private string PhoneStatus(string action)
    {
        if(settings.PrivateScreen)return "{}";
        var snapshot=ReadMonitorState();
        return JsonSerializer.Serialize(new{speed=snapshot==null?"—":$"↓ {BytesConverter.Format(snapshot.Down)}/с    ↑ {BytesConverter.Format(snapshot.Up)}/с",
            today="Сегодня · "+BytesConverter.Format(byteToday),apps=string.Join("\n",latestApps.OrderByDescending(a=>a.Total).Take(8).Select(a=>Path.GetFileName(a.App)+"   "+BytesConverter.Format(a.Total))),
            shield=shield?.Paused==true?"Щит на паузе":shield?.Active==true?"Щит включён":"Щит выключен",action});
    }
    private void ReplaceSettings(Preferences next)
    {
        settings=next;
        if(settings.PrivateScreen)live?.Close();
        connections.Quality.Schedule(next.ProbeMinutes);
        ApplyLook();RefreshConnection();revision++;nextCaps=0;
    }
    private Preferences ReadPreferences()
    {
        try{return Paths.Read<Preferences>(paths.Settings)??new();}
        catch(JsonException ex)
        {
            paths.Log("Повреждение настроек",ex);
            var backup=Paths.Read<Preferences>(paths.Settings+".bak");
            if(backup==null)throw;
            File.Copy(paths.Settings,paths.Settings+"."+DateTime.UtcNow.Ticks+".damaged");
            Paths.Write(paths.Settings,backup);
            return backup;
        }
    }
}
