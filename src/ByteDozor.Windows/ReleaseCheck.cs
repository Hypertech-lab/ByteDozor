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
    internal static async Task<Version> Fetch(CancellationToken token)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var client=new HttpClient(RussiaNetwork.Handler()){MaxResponseContentBufferSize=2_000_000};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ByteDozor/"+Current);
        using var response=await client.GetAsync(RussiaNetwork.Releases+"index.json",timeout.Token);
        response.EnsureSuccessStatusCode();
        return Latest(await response.Content.ReadAsStringAsync(timeout.Token));
    }
}
public partial class MainWindow
{
    private async Task CheckForUpdateAsync()
    {
        try
        {
            var version=await ReleaseCheck.Fetch(closing.Token);
            if(version>ReleaseCheck.Current && !closing.IsCancellationRequested)desk.Note("Обновления","Доступен БайтДозор "+version,"Открыть выпуски можно в разделе «Система».");
            if(version>ReleaseCheck.Current && !closing.IsCancellationRequested && settings.Plus.AutoInstall && SecureUpdate.Available)
            {
                await Task.Run(()=>SettingsFile.Backup(paths,settings,shield));
                if(await SecureUpdate.Prepare(version,closing.Token))return;
            }
            if(version>ReleaseCheck.Current && !closing.IsCancellationRequested && !game.Quiet)
                tray.ShowBalloonTip(8000,"Доступен БайтДозор "+version,"Откройте «Мой дозор» → «Система» → «Открыть выпуски на bytedozor.ru».",Forms.ToolTipIcon.Info);
        }
        catch(Exception){ /* Optional checks must not interrupt startup or collection. */ }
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
            var version=await ReleaseCheck.Fetch(stop.Token);
            SystemStatus.Text=version>ReleaseCheck.Current?$"Доступна версия {version}. Откройте выпуски на bytedozor.ru.":$"Установлена актуальная версия {ReleaseCheck.Current}.";
        }
        catch(InvalidOperationException ex){SystemStatus.Text=ex.Message;}
        catch(Exception){SystemStatus.Text="Проверка недоступна. Откройте выпуски на bytedozor.ru.";}
        finally{CheckRelease.IsEnabled=true;}
    }
}
