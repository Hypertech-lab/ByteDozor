using System.Diagnostics;
using System.Net.Http;
using System.Reflection.PortableExecutable;

namespace ByteDozor.Windows;
internal static class SecureUpdate
{
    internal static bool Available
    {
        get
        {
            if(!Paths.InProgramFiles || Environment.ProcessPath==null)return false;
            try{using var file=File.OpenRead(Environment.ProcessPath);using var pe=new PEReader(file);return pe.PEHeaders.PEHeader?.CertificateTableDirectory.Size>0;}
            catch(Exception){return false;}
        }
    }
    internal static async Task<bool> Prepare(Version version,CancellationToken token)
    {
        if(!Available || version<=ReleaseCheck.Current || version.Build<0 || version.Revision!=-1)return false;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(6));
        var name=$"ByteDozor-Setup-{version}.exe";
        string path=Path.Combine(Paths.Installed,"update-"+Guid.NewGuid().ToString("N")+".exe");
        try
        {
            string cli=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"GitHub CLI","gh.exe");
            if(File.Exists(cli))
            {
                var args=new ProcessStartInfo(cli){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Paths.Installed};
                foreach(string a in new[]{"release","download","v"+version,"--repo","Hypertech-lab/ByteDozor","--pattern",name,"--output",path})args.ArgumentList.Add(a);
                args.Environment["GH_PROMPT_DISABLED"]="1";
                using var download=Process.Start(args)!;
                using var kill=timeout.Token.Register(()=>{try{download.Kill();}catch(Exception){}});
                await download.WaitForExitAsync(timeout.Token);
                if(download.ExitCode!=0)return false;
            }
            else
            {
                using var client=new HttpClient(new HttpClientHandler{UseCookies=false}){MaxResponseContentBufferSize=180_000_000};
                var data=await client.GetByteArrayAsync($"https://github.com/Hypertech-lab/ByteDozor/releases/download/v{version}/{name}",timeout.Token);
                await File.WriteAllBytesAsync(path,data,timeout.Token);
            }
            if(new FileInfo(path).Length is <1000000 or >180000000)return false;
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
                {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Paths.Installed};
            start.Environment["BD_APP"]=Environment.ProcessPath;
            start.Environment["BD_SETUP"]=path;
            start.Environment["BD_VERSION"]=version+".0";
            start.Environment["BD_PID"]=Environment.ProcessId.ToString();
            foreach(string arg in new[]{"-NoProfile","-NonInteractive","-Command"})start.ArgumentList.Add(arg);
            start.ArgumentList.Add("""
                $ErrorActionPreference='Stop'
                try {
                    $old=Get-AuthenticodeSignature -LiteralPath $env:BD_APP
                    $new=Get-AuthenticodeSignature -LiteralPath $env:BD_SETUP
                    if($old.Status -ne 'Valid' -or $new.Status -ne 'Valid' -or !$old.SignerCertificate -or
                        $old.SignerCertificate.Thumbprint -ne $new.SignerCertificate.Thumbprint){exit 1}
                    $info=[Diagnostics.FileVersionInfo]::GetVersionInfo($env:BD_SETUP)
                    if($info.FileVersion -ne $env:BD_VERSION -or $info.ProductName -ne 'БайтДозор'){exit 2}
                    Wait-Process -Id ([int]$env:BD_PID) -Timeout 86400
                    if(!(Test-Path -LiteralPath $env:BD_APP)){exit 3}
                    $verified=Get-AuthenticodeSignature -LiteralPath $env:BD_SETUP
                    if($verified.Status -ne 'Valid' -or $verified.SignerCertificate.Thumbprint -ne $old.SignerCertificate.Thumbprint){exit 4}
                    $run=Start-Process -FilePath $env:BD_SETUP -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCLOSEAPPLICATIONS' -Wait -PassThru -WindowStyle Hidden
                }finally{Remove-Item -LiteralPath $env:BD_SETUP -Force -ErrorAction SilentlyContinue}
                """);
            timeout.Token.ThrowIfCancellationRequested();
            using var worker=Process.Start(start);
            if(worker==null)return false;
            path="";
            return true;
        }
        finally{if(path.Length>0)File.Delete(path);}
    }
}
