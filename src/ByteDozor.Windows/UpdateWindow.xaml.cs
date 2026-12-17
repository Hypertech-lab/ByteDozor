using System.Windows;
using System.Windows.Controls;

namespace ByteDozor.Windows;

internal partial class UpdateWindow : Window
{
    private readonly UpdatePackage package;
    private readonly Func<Task> backup;
    private CancellationTokenSource? work;
    internal bool Skipped {get;private set;}
    internal FileStream? Installer {get;private set;}

    internal UpdateWindow(UpdatePackage package,Func<Task> backup,Version current)
    {
        this.package=package;
        this.backup=backup;
        InitializeComponent();
        TitleBar.Attach(this);
        Heading.Text="Доступен БайтДозор "+package.Version;
        Details.Text=$"Установлена {current}    ·    {package.Size/1e6:N1} МБ    ·    bytedozor.ru";
        foreach(var line in package.Notes)
        {
            var row=new DockPanel{Margin=new Thickness(0,5,0,5)};
            row.Children.Add(new TextBlock{Text="•",Width=18,Foreground=(System.Windows.Media.Brush)FindResource("Mint")});
            row.Children.Add(new TextBlock{Text=line});
            Notes.Children.Add(row);
        }
        Info.Text="Подпись выпуска проверена. После загрузки БайтДозор проверит файл, создаст резервную копию и закроется для запуска мастера.";
        Closing+=(_,e)=>{if(work!=null){e.Cancel=true;work.Cancel();}};
    }
    private void Skip_Click(object sender,RoutedEventArgs e){Skipped=true;Close();}
    private void Later_Click(object sender,RoutedEventArgs e){if(work!=null)work.Cancel();else Close();}
    private async void Install_Click(object sender,RoutedEventArgs e)
    {
        if(work!=null)return;
        using var cancel=new CancellationTokenSource();
        work=cancel;
        Meter.Value=0;
        Meter.Visibility=Visibility.Visible;
        Skip.IsEnabled=Go.IsEnabled=false;
        Later.Content="Отменить";
        Info.Text="Подключение к bytedozor.ru…";
        FileStream? file=null;
        try
        {
            var progress=new Progress<int>(value=>{
                if(work!=cancel)return;
                Meter.Value=value;
                Info.Text=value==100?"Проверяем установщик…":$"Загрузка   {value}%    ·    {package.Size*value/1e8:N1} из {package.Size/1e6:N1} МБ";
            });
            file=await package.Download(progress,cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            Info.Text="Создаём резервную копию данных…";
            await backup();
            cancel.Token.ThrowIfCancellationRequested();
            Installer=file;
            file=null;
        }
        catch(OperationCanceledException){Info.Text=cancel.IsCancellationRequested?"Обновление отменено.":"Сервер не ответил вовремя. Повторите попытку.";}
        catch(Exception ex){Info.Text="Обновление остановлено. "+ex.GetBaseException().Message;}
        finally
        {
            if(file!=null){file.Dispose();try{File.Delete(file.Name);}catch(IOException){}catch(UnauthorizedAccessException){}}
            work=null;
            Later.Content="Напомнить позже";
            Skip.IsEnabled=Go.IsEnabled=true;
            Meter.Visibility=Visibility.Collapsed;
        }
        if(Installer!=null)Close();
    }
}
