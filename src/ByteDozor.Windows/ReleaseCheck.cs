using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Forms=System.Windows.Forms;

namespace ByteDozor.Windows;

internal static class ReleaseCheck
{
    private const string Endpoint="repos/Hypertech-lab/ByteDozor/releases?per_page=30";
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
        var program=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"GitHub CLI","gh.exe");
        if(File.Exists(program))
        {
            // Read release metadata only. GitHub CLI handles the user's own session.
            var start=new ProcessStartInfo(program){UseShellExecute=false,RedirectStandardOutput=true,
                RedirectStandardError=true,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(program)!};
            start.ArgumentList.Add("api"); start.ArgumentList.Add("--hostname"); start.ArgumentList.Add("github.com");
            start.ArgumentList.Add(Endpoint);
            start.Environment["GH_PROMPT_DISABLED"]="1";start.Environment["GH_NO_UPDATE_NOTIFIER"]="1";
            start.Environment["GH_TELEMETRY"]="0";
            using var cli=Process.Start(start)??throw new IOException();
            using var cancel=timeout.Token.Register(()=>{try{if(!cli.HasExited)cli.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
            var output=cli.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors=cli.StandardError.ReadToEndAsync(timeout.Token);
            await cli.WaitForExitAsync(timeout.Token);
            await errors;
            var text=await output;
            if(cli.ExitCode==0)return Latest(text);
            throw new InvalidOperationException("Проверьте вход в GitHub CLI и доступ к выпускам.");
        }
        using var client=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})
            {MaxResponseContentBufferSize=2_000_000};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ByteDozor/"+Current);
        using var response=await client.GetAsync("https://api.github.com/"+Endpoint,timeout.Token);
        if(response.StatusCode==HttpStatusCode.NotFound)
            throw new InvalidOperationException("Закрытый репозиторий. Откройте выпуски в браузере под своим аккаунтом.");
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
                tray.ShowBalloonTip(8000,"Доступен БайтДозор "+version,"Откройте «Мой дозор» → «Система» → «Открыть выпуски на GitHub».",Forms.ToolTipIcon.Info);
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
            SystemStatus.Text=version>ReleaseCheck.Current?$"Доступна версия {version}. Откройте выпуски на GitHub.":$"Установлена актуальная версия {ReleaseCheck.Current}.";
        }
        catch(InvalidOperationException ex){SystemStatus.Text=ex.Message;}
        catch(Exception){SystemStatus.Text="Проверка недоступна. Откройте выпуски на GitHub.";}
        finally{CheckRelease.IsEnabled=true;}
    }
}
