using System.Windows;
using System.Windows.Input;

namespace ByteDozor.Windows;

public partial class MainWindow
{
    private CancellationTokenSource? ipRequest;
    private PublicIp? publicIp;
    private bool addressChanged = true;

    private void NetworkChanged(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (closing.IsCancellationRequested) return;
            addressChanged = true;
            ledger?.Invalidate();
            RefreshConnection(debounce: true);
        });
    }

    private void RefreshIp_Click(object sender, RoutedEventArgs e)
    {
        addressChanged = true;
        RefreshConnection();
    }

    private void ShowAddress(string country, string address, string help)
    {
        IpCountry.Text = country;
        IpAddress.Text = address;
        IpAddress.ToolTip = help;
        IpCountry.ToolTip = country;
        IpAddress.Cursor = publicIp == null ? Cursors.Arrow : Cursors.Hand;
    }

    private async void RefreshConnection(bool debounce = false)
    {
        if (!ready || closing.IsCancellationRequested) return;
        IpPanel.Visibility = settings.ShowPublicIp && !settings.PrivateScreen ? Visibility.Visible : Visibility.Collapsed;
        if (!settings.ShowPublicIp || settings.PrivateScreen || (!settings.Plus.History && (!IsVisible || WindowState == WindowState.Minimized)))
        {
            ipRequest?.Cancel();
            if (!settings.ShowPublicIp || settings.PrivateScreen) { publicIp = null; ShowAddress("Внешний IP","Скрыт",""); }
            addressChanged = true;
            return;
        }
        if (!addressChanged) return;
        addressChanged = false;
        ipRequest?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        ipRequest = request;
        RefreshIp.IsEnabled = false;
        publicIp = null;
        ShowAddress("Внешний IP", "Определяем…", "Проверка адреса через api.ipgeo.ru");
        try
        {
            if (debounce) await Task.Delay(1500, request.Token);
            var result = await PublicIp.GetAsync(request.Token);
            if (request.IsCancellationRequested) return;
            if(previousIp!=null && !previousIp.Equals(result.Address) && !settings.PrivateScreen)
                desk.Note("Сеть","Внешний IP изменился","Получен другой адрес выхода в интернет.");
            previousIp=result.Address;
            publicIp = result;
            _=FindProvider(result,request.Token);
            ShowAddress("Внешний IP  ·  " + result.CountryName, result.Address.ToString(),
                result.Address + "\nНажмите, чтобы скопировать. При VPN или прокси может отображаться адрес выхода.");
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        catch (Exception)
        {
            ShowAddress("Внешний IP", "Недоступен", "Проверьте интернет и нажмите кнопку обновления.");
        }
        finally
        {
            if (ipRequest == request)
            {
                RefreshIp.IsEnabled = true;
                ipRequest = null;
            }
        }
    }

    private void CopyIp_Click(object sender, MouseButtonEventArgs e)
    {
        if (publicIp == null) return;
        try { Clipboard.SetText(publicIp.Address.ToString()); }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            MessageBox.Show(this, "Буфер обмена занят. Попробуйте ещё раз.", "БайтДозор");
        }
    }
}
