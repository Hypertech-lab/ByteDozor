using System.Threading;
using System.Windows;

namespace ByteDozor.Windows;
public partial class App : Application
{
    private Mutex? instanceMutex;
    internal static FileStream? PendingSetup;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args is ["--browser-guard",var pid,var signal])
        {
            Shutdown(BrowserFilter.Guard(pid,signal));
            return;
        }
        if(e.Args is ["--setup-shield" or "--skip-shield", "new" or "update"])
        {
            if(!Paths.InProgramFiles){Shutdown(1);return;}
            try
            {
                Shield.SetupBrowser(WindowsProxy.UserRoot,e.Args[0]=="--setup-shield",e.Args[1]=="new",Shield.DataRoot);
                Paths.Write(Path.Combine(Shield.DataRoot,"browser-v1.json"),new{Version=1});
                Shutdown(0);
            }
            catch(Exception){Shutdown(1);}
            return;
        }
        if(e.Args is ["--remove-shield"])
        {
            try
            {
                if(!Paths.InProgramFiles){Shutdown(1);return;}
                BrowserFilter.Recover(WindowsProxy.UserRoot,new WindowsProxy());
                // A legacy hosts section can only be removed by explicit user action in the Shield panel.
                Shutdown(0);
            }
            catch(FileNotFoundException){Shutdown(0);}
            catch(Exception){Shutdown(1);}
            return;
        }
        if (e.Args.Contains("--service") && !Environment.UserInteractive)
        {
            System.ServiceProcess.ServiceBase.Run(new MonitorService());
            Shutdown();
            return;
        }
        instanceMutex = new Mutex(true, @"Local\ByteDozor-Desktop-v1", out bool first);
        if (!first)
        {
            MessageBox.Show("БайтДозор уже запущен в этой сессии Windows.", "БайтДозор");
            Shutdown();
            return;
        }
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        instanceMutex?.Dispose();
        if(PendingSetup is {} setup)
        {
            using(setup)
            {
                try
                {
                    using var installer=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup.Name)
                        {UseShellExecute=false,WorkingDirectory=Paths.Installed});
                }
                catch(Exception ex){MessageBox.Show("Не удалось запустить установщик. "+ex.Message,"БайтДозор");}
            }
        }
        base.OnExit(e);
    }
}
