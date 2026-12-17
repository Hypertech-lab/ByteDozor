using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ByteDozor.Windows;

internal sealed partial class PlusSettings
{
    public bool Widget {get;set;}
    public double Opacity {get;set;}=.9;
    public double Scale {get;set;}=1;
    public bool History {get;set;}
    public bool AutoInstall {get;set;}
    public bool Offers {get;set;}=true;
    public bool Quiet {get;set;}=true;
    public bool Overlay {get;set;}=true;
    public bool Priority {get;set;}
    public string Game {get;set;}="";
    public string Background {get;set;}="";
    public bool Alerts {get;set;}=true;
}
internal sealed record RunningApp(int Id,string Path)
{
    internal string Name=>System.IO.Path.GetFileNameWithoutExtension(Path);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    internal static RunningApp? Foreground()
    {
        try
        {
            GetWindowThreadProcessId(GetForegroundWindow(),out int id);
            using var p=Process.GetProcessById(id);
            if(p.MainModule?.FileName is string path)return new(p.Id,path);
        }
        catch(Exception){}
        return null;
    }
    internal bool Alive()
    {
        try{using var p=Process.GetProcessById(Id);return !p.HasExited && string.Equals(Path,p.MainModule?.FileName,StringComparison.OrdinalIgnoreCase);}
        catch(Exception){return false;}
    }
    internal bool Game(string custom)=>Path.Equals(custom,StringComparison.OrdinalIgnoreCase) ||
        Name.ToLowerInvariant() is "cs2" or "dota2" or "eldenring" or "wow" or "gta5" or "gta5_enhanced" or "pathofexile" or "pathofexile_x64" or "pathofexilesteam" or "pathofexile_x64steam" or "pathofexile2" or "pathofexile2steam" or "pathofexile2_x64" or "fortniteclient-win64-shipping" or "r5apex" or "valorant-win64-shipping" or "cyberpunk2077" or "league of legends" or "worldoftanks" or "tanks" or "overwatch" or "tslgame" or "rdr2" or "starfield" or "warframe.x64" or "destiny2" or "escapefromtarkov" or "rustclient" or "helldivers2" or "witcher3" or "bg3" or "bg3_dx11" or "diablo iv" or "forzahorizon5" or "skyrimse" or "aces" or "rocketleague" or "bf2042" or "cod" or "genshinimpact" or "minecraft.windows" or "factorio" or "valheim" or "terraria" or "b1-win64-shipping" or "eu4" or "wotblitz" or "warhammer3" or "hades2" or "eso64";
}

internal sealed class FamilyAccess
{
    internal string Applied {get;private set;}="";
    internal string Error {get;private set;}="";
    internal bool Busy {get;private set;}
    private long retry;
    internal static string Target(Shield? shield,int hour)=>shield is {Active:true} && shield.Rules.InHours(hour)?shield.Rules.ScheduledApp:"";
    internal async Task Sync(string path,bool force=false)
    {
        if(Busy || !force && Environment.TickCount64<retry)return;
        Busy=true;
        try
        {
            if(path!=Applied)
            {
                if(Applied!="")
                {
                    await Bandwidth.Run(GameSession.Policy(Applied,true,true,true));
                    Applied="";
                }
                if(path!="")
                {
                    await Bandwidth.Run(GameSession.Policy(path,true,false,true));
                    Applied=path;
                }
            }
            Error="";
        }
        catch(Exception)
        {
            Error="Брандмауэр Windows не применил смену расписания для приложения. Повтор через минуту.";
            retry=Environment.TickCount64+60000;
        }
        finally{Busy=false;}
    }
}

internal sealed class GameSession
{
    internal RunningApp? Active {get;private set;}
    internal bool Busy {get;private set;}
    internal bool Quiet,Overlay;
    internal string Error="";
    private readonly List<ProcessStartInfo> undo=[];
    internal static ProcessStartInfo Policy(string path,bool block,bool remove,bool family=false)
    {
        var cmd=Bandwidth.Command(path,0,2,remove);
        cmd.Environment["BYTEDOZOR_RULE"]=(family?"ByteDozor-Family-":"ByteDozor-Play-")+Bandwidth.Name(path);
        if(block)
        {
            cmd.ArgumentList.RemoveAt(cmd.ArgumentList.Count-1);
            cmd.ArgumentList.Add("""
                $ErrorActionPreference='Stop'
                try{
                  Import-Module (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\Modules\NetSecurity\NetSecurity.psd1')
                  $name=$env:BYTEDOZOR_RULE
                  $old=Get-NetFirewallRule -PolicyStore ActiveStore -Name $name -ErrorAction SilentlyContinue
                  if($env:BYTEDOZOR_REMOVE -eq '1'){
                    if($old){Remove-NetFirewallRule -Name $name -PolicyStore ActiveStore -Confirm:$false}
                  } else {
                    if($old){exit 11}
                    New-NetFirewallRule -Name $name -DisplayName $name -Direction Outbound -Program $env:BYTEDOZOR_APP -Action Block -RemoteAddress Internet -PolicyStore ActiveStore | Out-Null
                  }
                  exit 0
                }catch{exit 12}
                """);
        }
        return cmd;
    }
    internal async Task Start(RunningApp game,PlusSettings s)
    {
        if(Busy || Active!=null || !game.Alive())throw new InvalidOperationException("Игра уже закрыта или режим активен.");
        if(game.Path.Equals(s.Background,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Игра совпадает с выбранным фоновым приложением.");
        Busy=true;Error="";
        Active=game;
        try
        {
            async Task Apply(string path,bool block)
            {
                var revert=Policy(path,block,true);
                await Bandwidth.Run(Policy(path,block,false));
                undo.Add(revert);
            }
            if(s.Priority)await Apply(game.Path,false);
            if(s.Background.Length>0)await Apply(s.Background,true);
            Quiet=s.Quiet;Overlay=s.Overlay;
        }
        catch
        {
            await Restore();
            throw;
        }
        finally{Busy=false;}
    }
    private async Task Restore()
    {
        Quiet=Overlay=false;
        foreach(var cmd in undo.ToArray())
        {
            try{await Bandwidth.Run(cmd);undo.Remove(cmd);}
            catch(Exception){Error="Не удалось снять временное правило. Повторите остановку или перезагрузите Windows.";}
        }
        if(undo.Count==0){Active=null;Error="";}
    }
    internal async Task Stop()
    {
        if(Busy)return;
        Busy=true;
        try{await Restore();}finally{Busy=false;}
    }
}
