using System.Diagnostics;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal partial class WatchWindow
{
    private void ProfileChanged(object sender,RoutedEventArgs e){if(ready) LoadProfile();}
    private void LoadProfile()
    {
        ProfileApps.Children.Clear();
        int id=Profile.SelectedIndex;
        var selected=prefs.Profiles.GetValueOrDefault(id)??[];
        var apps=TrafficStore.GroupApps(rows).Where(x=>x.Foreign>0 && !string.IsNullOrWhiteSpace(x.Exe))
            .GroupBy(x=>x.Exe,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Foreign),StringComparer.OrdinalIgnoreCase);
        foreach(var file in selected) apps.TryAdd(file,0);
        foreach(var (file,size) in apps.OrderByDescending(x=>x.Value))
        {
            if(!System.IO.Path.IsPathFullyQualified(file) || file.StartsWith(@"\\") ||
               file.Contains('%') || file.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase) ||
               file.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase) ||
               prefs.Exceptions.Contains(file,StringComparer.OrdinalIgnoreCase) || !File.Exists(file))continue;
            var item=new CheckBox{Tag=file,IsChecked=selected.Contains(file,StringComparer.OrdinalIgnoreCase),Margin=new Thickness(4,7,4,7),
                Content=System.IO.Path.GetFileName(file)+"    ·    "+Format(size)+"    ·    "+file,ToolTip=file};
            ProfileApps.Children.Add(item);
        }
        ProfileStatus.Text=ProfileApps.Children.Count==0?"Нет подходящих программ с зарубежным трафиком за 35 дней.":
            "Подборки сохраняются отдельно. Перед сменой активной подборки снимите её правила. Исключения и системные файлы скрыты.";
    }
    private string[] Chosen()=>ProfileApps.Children.OfType<CheckBox>().Where(x=>x.IsChecked==true).Select(x=>(string)x.Tag).ToArray();
    private void SaveProfile_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            prefs.Profiles[Profile.SelectedIndex]=Chosen();
            Paths.Write(paths.Settings,prefs);
            ProfileStatus.Text="Подборка сохранена. Сетевые правила не изменились.";
        }
        catch(Exception ex){ProfileStatus.Text=ex.Message;}
    }
    private bool Confirm(string message)=>MessageBox.Show(this,message,"БайтДозор",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    private async Task Manage(Func<Task> action,TextBlock output)
    {
        if(busy)return;
        busy=true; Tabs.IsEnabled=Pages.IsEnabled=false;
        output.Text="Выполняется…";
        try{await action();}
        catch(Exception ex){output.Text=ex.GetBaseException().Message;}
        finally{busy=false; Tabs.IsEnabled=Pages.IsEnabled=true;}
    }
    private async void ApplyProfile_Click(object sender,RoutedEventArgs e)
    {
        var selected=Chosen();
        int id=Profile.SelectedIndex;
        if(selected.Length is 0 or >10){ProfileStatus.Text="Выберите от 1 до 10 программ за одно применение.";return;}
        await Manage(async ()=>
        {
            var count=await Task.Run(()=>
            {
                if(AccessRules.ProfilePaths(id).Length>0)throw new InvalidOperationException("Профиль уже включён. Сначала снимите его правила.");
                return selected.Sum(file=>AccessRules.Plan(file).Length);
            });
            if(!Confirm($"Закрыть исходящие подключения к зарубежным адресам для выбранных программ во всех сетях?\n\n{string.Join("\n",selected)}\n\nПравил: {count}. Они останутся до снятия профиля."))
            {ProfileStatus.Text="Отменено.";return;}
            await Task.Run(()=>
            {
                try{foreach(var file in selected)AccessRules.Apply(file,AccessRules.Plan(file),id);}
                catch{AccessRules.ClearProfile(id);throw;}
            });
            ProfileStatus.Text="Правила включены. Для отмены нажмите «Снять профиль».";
        },ProfileStatus);
    }
    private async void ReleaseProfile_Click(object sender,RoutedEventArgs e)
    {
        int id=Profile.SelectedIndex;
        await Manage(async ()=>
        {
            var active=await Task.Run(()=>AccessRules.ProfilePaths(id));
            if(active.Length==0){ProfileStatus.Text="У профиля нет активных правил.";return;}
            if(!Confirm("Снять правила выбранного профиля?\n\n"+string.Join("\n",active))){ProfileStatus.Text="Отменено.";return;}
            await Task.Run(()=>AccessRules.ClearProfile(id));
            ProfileStatus.Text="Правила этого профиля сняты.";
        },ProfileStatus);
    }
    private void Release_Click(object sender,RoutedEventArgs e)
    {
        try{Process.Start(new ProcessStartInfo("https://github.com/Hypertech-lab/ByteDozor/releases"){UseShellExecute=true});}
        catch(Exception){SystemStatus.Text="Откройте github.com/Hypertech-lab/ByteDozor/releases в браузере.";}
    }
    private async void Backup_Click(object sender,RoutedEventArgs e)
    {
        await Manage(async ()=>
        {
            await Task.Run(()=>{paths.Store.Save();paths.Store.Backup();});
            Paths.Write(paths.Settings+".bak",prefs);
            SystemStatus.Text="Готово. Файлы traffic.db.bak и settings.json.bak в "+paths.Root;
        },SystemStatus);
    }
    private void Startup_Click(object sender,RoutedEventArgs e)
    {
        bool enable=sender==EnableStartup;
        if(!Paths.InProgramFiles || paths.ServiceMode)return;
        if(enable && !Confirm("Запускать БайтДозор с правами администратора в трее при каждом входе текущего пользователя в Windows?"))return;
        try
        {
            Startup.Set(enable);
            SystemStatus.Text=enable?"Автозапуск включён.":"Автозапуск выключен.";
        }
        catch(Exception ex){SystemStatus.Text=ex.Message;}
    }
}

internal static class Startup
{
    public static void Set(bool enable)
    {
        var exe=Path.Combine(Paths.Installed,"ByteDozor.exe");
        if(!Paths.InProgramFiles || !exe.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase) ||
            (File.GetAttributes(Paths.Installed)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Нужна обычная установка.");
        using var identity=WindowsIdentity.GetCurrent();
        string sid=identity.User!.Value;
        string name="ByteDozor-Login-"+sid;
        dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true)!)!;
        scheduler.Connect();
        dynamic folder=scheduler.GetFolder(@"\");
        foreach(dynamic old in folder.GetTasks(1))
        {
            if(!name.Equals((string)old.Name,StringComparison.OrdinalIgnoreCase))continue;
            dynamic actions=old.Definition.Actions;
            if(actions.Count!=1 || !exe.Equals((string)actions[1].Path,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Имя задачи уже занято.");
            if(!enable)folder.DeleteTask(name,0);
            return;
        }
        if(!enable)return;
        dynamic task=scheduler.NewTask(0);
        task.RegistrationInfo.Description="БайтДозор — запуск в трее";
        task.Principal.UserId=sid;
        task.Principal.LogonType=3;
        task.Principal.RunLevel=1;
        task.Settings.ExecutionTimeLimit="PT0S";
        task.Settings.DisallowStartIfOnBatteries=false;
        task.Settings.StopIfGoingOnBatteries=false;
        dynamic trigger=task.Triggers.Create(9);
        trigger.UserId=sid;
        dynamic action=task.Actions.Create(0);
        action.Path=exe; action.Arguments="--tray";
        action.WorkingDirectory=Paths.Installed;
        folder.RegisterTaskDefinition(name,task,2,sid,null,3,null);
    }
}
