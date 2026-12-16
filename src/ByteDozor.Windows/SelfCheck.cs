using System.Net;
using System.Net.Sockets;
using System.Windows;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal static class SelfCheck
{
    // Only exchange data between sockets bound to the loopback interface.
    internal static async Task SendAsync(CancellationToken token)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var sender = new TcpClient(AddressFamily.InterNetwork);
        await sender.ConnectAsync((IPEndPoint)listener.LocalEndpoint,token);
        using var receiver = await listener.AcceptTcpClientAsync(token);
        byte[] bytes = new byte[16384];
        await sender.GetStream().WriteAsync(bytes,token);
        await receiver.GetStream().ReadExactlyAsync(bytes,token);
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        using var client = new UdpClient(AddressFamily.InterNetwork);
        await client.SendAsync(bytes.AsMemory(0,1024),(IPEndPoint)udp.Client.LocalEndPoint!,token);
        await udp.ReceiveAsync(token);
    }

    internal static long LocalBytes(TrafficStore store, DateOnly from, string exe) =>
        store.Snapshot(from,from.AddDays(1)).Where(r=>r.Zone==TrafficZone.Local &&
            r.Exe.Equals(exe,StringComparison.OrdinalIgnoreCase)).Sum(r=>r.Total);
}

public partial class MainWindow
{
    private MonitorState? ReadMonitorState() =>
        engine?.Latest ?? (paths.ServiceMode ? Paths.Read<MonitorState>(paths.State) : null);

    private async void Check_Click(object sender,RoutedEventArgs e)
    {
        if (!ready || !CheckButton.IsEnabled) return;
        CheckButton.IsEnabled=false;
        ToggleButton.IsEnabled=false;
        CheckButton.Content="Проверяю…";
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(13));
            var token=timeout.Token;
            if (File.Exists(paths.Pause))
            {
                MessageBox.Show(this,"Сбор остановлен. Нажмите «Запустить», затем «Проверить».","БайтДозор");
                return;
            }
            MonitorState? state=ReadMonitorState();
            for (int i=0;i<20 && (state==null || state.Status!="Сбор трафика" ||
                DateTime.UtcNow-state.Utc>TimeSpan.FromSeconds(15));i++)
            {
                await Task.Delay(250,token);
                state=ReadMonitorState();
            }
            if (state==null || DateTime.UtcNow-state.Utc>TimeSpan.FromSeconds(15) || state.Status!="Сбор трафика")
            {
                MessageBox.Show(this,"Сбор пока не запущен. "+(state?.Status??"Нет связи со сборщиком.")+
                    "\nЗакройте программу через трей и снова запустите её от имени администратора.",
                    "БайтДозор",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            var day=DateOnly.FromDateTime(DateTime.Now);
            var exe=Environment.ProcessPath!;
            var before=await Task.Run(()=>SelfCheck.LocalBytes(paths.Store,day,exe),token);
            await SelfCheck.SendAsync(token);
            var delta=0L;
            for (int i=0;i<12 && delta<=0;i++)
            {
                await Task.Delay(500,token);
                delta=await Task.Run(()=>SelfCheck.LocalBytes(paths.Store,day,exe),token)-before;
            }
            token.ThrowIfCancellationRequested();
            var after=ReadMonitorState() ?? state;
            bool ok=delta>0 && after.GeoReady && after.Problem==null &&
                after.Errors==state.Errors && after.Lost==state.Lost && after.Status=="Сбор трафика";
            var traffic=delta>0 ? "Учтён локальный трафик программы: "+BytesConverter.Format(delta)+"." :
                "Windows не показала тестовый обмен. Включите видео в браузере и проверьте рост счётчика «Всего».";
            var geo=after.GeoReady ? "База стран загружена." : "Не удалось открыть встроенную базу стран. Переустановите БайтДозор.";
            var issue=after.Errors!=state.Errors || after.Lost!=state.Lost ? "\nВо время проверки были ошибки или потери событий." : "";
            if (after.Problem!=null && after.GeoReady) issue+="\n"+after.Problem;
            MessageBox.Show(this,traffic+"\n"+geo+issue+"\n\nПроверка проходит внутри компьютера и не расходует интернет-трафик.",
                ok?"Проверка пройдена":"Требуется проверка",MessageBoxButton.OK,ok?MessageBoxImage.Information:MessageBoxImage.Warning);
        }
        catch(OperationCanceledException) when (closing.IsCancellationRequested) {}
        catch(OperationCanceledException) { MessageBox.Show(this,"Истекло время проверки. Повторите её после запуска сбора.","БайтДозор"); }
        catch(Exception ex) { Error("Проверка БайтДозора",ex); }
        finally
        {
            CheckButton.Content="Проверить";
            CheckButton.IsEnabled=ToggleButton.IsEnabled=true;
        }
    }
}
