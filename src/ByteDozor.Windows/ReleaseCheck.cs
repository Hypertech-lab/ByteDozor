using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Forms=System.Windows.Forms;

namespace ByteDozor.Windows;

internal static class ReleaseCheck
{
    internal static readonly Version Current=Version.Parse(typeof(ReleaseCheck).Assembly.GetName().Version!.ToString(3));
    internal static Version Latest(string text)
    {
        using var json=JsonDocument.Parse(text);
        Version? best=null;
        foreach(var release in json.RootElement.EnumerateArray())
        {
            if(release.GetProperty("draft").GetBoolean()) continue;
            var tag=release.GetProperty("tag_name").GetString();
            if(tag==null || !tag.StartsWith('v') || !Version.TryParse(tag[1..],out var version)
                || version.Build<0 || version.Revision!=-1 || tag!="v"+version) continue;
            if(!release.GetProperty("assets").EnumerateArray().Any(a=>
                a.GetProperty("name").GetString()==$"ByteDozor-Setup-{version}.exe" &&
                a.GetProperty("state").GetString()=="uploaded"))continue;
            if(best==null || version>best)best=version;
        }
        return best??throw new InvalidDataException("Нет доступных установщиков.");
    }
    internal static async Task<(Version Version,UpdatePackage? Package)> Fetch(CancellationToken token)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var client=new HttpClient(RussiaNetwork.Handler()){MaxResponseContentBufferSize=2_000_000};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ByteDozor/"+Current);
        using var response=await client.GetAsync(RussiaNetwork.Releases+"index.json",timeout.Token);
        response.EnsureSuccessStatusCode();
        var text=await response.Content.ReadAsStringAsync(timeout.Token);
        var version=Latest(text);
        return (version,version>Current?UpdatePackage.Parse(text,version):null);
    }
}
public partial class MainWindow
{
    private DateTimeOffset nextUpdate;
    private bool checkingUpdate,updateDialog,autoPrepared;
    private UpdatePackage? pending;
    private string announced="";
    private void PollUpdates()
    {
        if(!ready || closing.IsCancellationRequested || checkingUpdate || updateDialog || autoPrepared || App.PendingSetup!=null)return;
        if(!settings.CheckUpdates){nextUpdate=default;pending=null;announced="";return;}
        var now=DateTimeOffset.UtcNow;
        if(now>=nextUpdate)
        {
            nextUpdate=now+UpdateSchedule.Interval;
            _=CheckForUpdateAsync();
            return;
        }
        if(pending is not {} package || game.Quiet || !UpdateSchedule.Notify(settings,package.Version,now))return;
        if(announced!=package.Version)
        {
            announced=package.Version;
            desk.Note("Обновления","Доступен БайтДозор "+package.Version,"Откройте программу, чтобы посмотреть изменения.");
            if(!IsActive)tray.ShowBalloonTip(8000,"Доступен БайтДозор "+package.Version,
                "Откройте БайтДозор для просмотра изменений и установки.",Forms.ToolTipIcon.Info);
        }
        if(IsActive && IsVisible && IsEnabled && WindowState!=WindowState.Minimized && !opening)
            ShowUpdate(this,package);
    }
    private async Task CheckForUpdateAsync()
    {
        checkingUpdate=true;
        try
        {
            try{UpdatePackage.ClearOldDownloads();}catch(Exception ex){paths.Log("Очистка установщиков",ex);}
            var (version,package)=await ReleaseCheck.Fetch(closing.Token);
            if(closing.IsCancellationRequested || !settings.CheckUpdates || updateDialog || App.PendingSetup!=null)return;
            pending=package;
            if(package!=null && UpdateSchedule.Notify(settings,package.Version,DateTimeOffset.UtcNow)
                && settings.Plus.AutoInstall && SecureUpdate.Available)
            {
                await BackupForUpdate();
                autoPrepared=await SecureUpdate.Prepare(version,closing.Token,package);
            }
        }
        catch(Exception ex){if(!closing.IsCancellationRequested)paths.Log("Проверка обновлений",ex);}
        finally{checkingUpdate=false;}
    }
    private Task BackupForUpdate()=>Task.Run(()=>SettingsFile.Backup(paths,settings,shield));

    internal async Task<string> ManualUpdate(Window owner,CancellationToken token)
    {
        if(updateDialog || checkingUpdate)return "Уже идёт проверка. Повторите через несколько секунд.";
        if(autoPrepared || App.PendingSetup!=null)return "Обновление подготовлено. Выйдите из программы для установки.";
        checkingUpdate=true;
        try
        {
            var (_,package)=await ReleaseCheck.Fetch(token);
            if(token.IsCancellationRequested || closing.IsCancellationRequested)return "";
            if(package==null)return $"Установлена актуальная версия {ReleaseCheck.Current}.";
            ShowUpdate(owner,package);
            return "Доступна версия "+package.Version+".";
        }
        catch(InvalidDataException ex){return ex.Message;}
        catch(Exception ex){paths.Log("Проверка обновлений",ex);return "Не удалось проверить выпуск. Повторите позже или откройте bytedozor.ru.";}
        finally{checkingUpdate=false;}
    }

    private void ShowUpdate(Window owner,UpdatePackage package)
    {
        updateDialog=true;
        pending=null;
        announced="";
        try
        {
            var dialog=new UpdateWindow(package,BackupForUpdate,ReleaseCheck.Current){Owner=owner};
            dialog.ShowDialog();
            if(closing.IsCancellationRequested){dialog.Installer?.Dispose();return;}
            if(dialog.Installer is {} setup)
            {
                App.PendingSetup=setup;
                Dispatcher.BeginInvoke(new Action(()=>{
                    if(owner!=this && owner.IsLoaded)owner.Close();
                    exiting=true;
                    Close();
                }));
                return;
            }
            var now=DateTimeOffset.UtcNow;
            UpdateSchedule.Remember(settings,package.Version,dialog.Skipped,now);
            nextUpdate=now+UpdateSchedule.Interval;
            Paths.Write(paths.Settings,settings);
        }
        catch(Exception ex){Error("Обновление",ex);}
        finally{updateDialog=false;}
    }
}
internal partial class WatchWindow
{
    private async void CheckRelease_Click(object sender,RoutedEventArgs e)
    {
        CheckRelease.IsEnabled=false;
        SystemStatus.Text="Проверяем выпуски…";
        try
        {
            if(Owner is MainWindow main)SystemStatus.Text=await main.ManualUpdate(this,stop.Token);
        }
        finally{CheckRelease.IsEnabled=true;}
    }
}
