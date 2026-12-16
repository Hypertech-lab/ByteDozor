using System.Threading;
using System.Windows;

namespace ByteDozor.Windows;
public partial class App : Application
{
    private Mutex? instanceMutex;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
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
        base.OnExit(e);
    }
}
