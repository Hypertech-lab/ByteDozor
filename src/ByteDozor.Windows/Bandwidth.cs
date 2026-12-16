using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace ByteDozor.Windows;

internal static class Bandwidth
{
    internal static string Name(string path)=>"ByteDozor-"+Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())))[..24];

    // The command is constant. No application names or editable text are used as script source.
    internal static ProcessStartInfo Command(string path,int megabits,int priority,bool remove)
    {
        if(!Path.IsPathFullyQualified(path) || !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(@"\\") || path.IndexOfAny(['*','?','%','[',']'])>=0 ||
            (!remove && !File.Exists(path)) || Path.GetFullPath(path).StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase)
            || path.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Нужен локальный EXE программы с известным путём.");
        if(!remove && (megabits<0 || megabits>10000 || priority is <0 or >2 || megabits==0 && priority==0))
            throw new ArgumentException("Задайте скорость или выберите приоритет.");
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
        {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory};
        foreach(var arg in new[]{"-NoProfile","-NonInteractive","-Command"})start.ArgumentList.Add(arg);
        start.ArgumentList.Add("""
            $ErrorActionPreference='Stop'
            try {
              Import-Module (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\Modules\NetQos\NetQos.psd1')
              $name=$env:BYTEDOZOR_RULE
              $old=Get-NetQosPolicy -PolicyStore ActiveStore|Where-Object Name -eq $name
              if($env:BYTEDOZOR_REMOVE -eq '1'){
                if($old){Remove-NetQosPolicy -PolicyStore ActiveStore -Name $name -Confirm:$false}
                exit 0
              }
              if($old){exit 11}
              $config=@{Name=$name;PolicyStore='ActiveStore';AppPathNameMatchCondition=$env:BYTEDOZOR_APP}
              if([long]$env:BYTEDOZOR_RATE -gt 0){$config.ThrottleRateActionBitsPerSecond=[long]$env:BYTEDOZOR_RATE}
              if($env:BYTEDOZOR_CLASS -eq '1'){$config.DSCPAction=8}
              if($env:BYTEDOZOR_CLASS -eq '2'){$config.DSCPAction=34}
              New-NetQosPolicy @config|Out-Null
              exit 0
            } catch {exit 12}
            """);
        start.Environment["BYTEDOZOR_APP"]=Path.GetFullPath(path);
        start.Environment["BYTEDOZOR_RULE"]=Name(path);
        start.Environment["BYTEDOZOR_REMOVE"]=remove?"1":"0";
        start.Environment["BYTEDOZOR_RATE"]=(megabits*1000000L).ToString(CultureInfo.InvariantCulture);
        start.Environment["BYTEDOZOR_CLASS"]=priority.ToString(CultureInfo.InvariantCulture);
        return start;
    }
    internal static async Task Run(ProcessStartInfo command)
    {
        using var process=Process.Start(command)??throw new IOException("Не удалось запустить управление QoS.");
        await process.WaitForExitAsync();
        if(process.ExitCode==11)throw new InvalidOperationException("Правило уже существует. Сначала снимите его.");
        if(process.ExitCode!=0)throw new InvalidOperationException("Windows не приняла правило. Проверьте поддержку NetQoS и права администратора.");
    }
}

internal partial class OptionsWindow
{
    private async void Bandwidth_Click(object sender,RoutedEventArgs e)
    {
        if(app==null || working)return;
        bool remove=sender==Unlimit;
        if(!int.TryParse(Rate.Text,out var cap)&&!remove){Warning.Text="Укажите целое число от 0 до 10000 Мбит/с.";return;}
        try
        {
            var command=Bandwidth.Command(app,cap,Priority.SelectedIndex,remove);
            var prompt=remove?"Снять правило скорости БайтДозора для этой программы?":
                "Применить правило для всей отдачи приложения, включая локальную сеть? Оно действует до снятия или перезагрузки Windows.";
            if(!Confirm(prompt+"\n\n"+app))return;
            await Work(async ()=>
            {
                await Bandwidth.Run(command);
                QosStatus.Text=remove?"Ограничение снято.":"Правило QoS добавлено в текущий сеанс Windows.";
            });
        }
        catch(Exception ex){Warning.Text=ex.Message;}
    }
}
