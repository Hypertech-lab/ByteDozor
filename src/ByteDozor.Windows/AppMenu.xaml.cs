using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ByteDozor.Windows;

internal partial class AppMenu : ContextMenu
{
    internal static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(string), typeof(AppMenu));

    public string Status
    {
        get => (string)GetValue(StatusProperty);
        private set => SetValue(StatusProperty, value);
    }

    private readonly MainWindow owner;
    private readonly string exe;
    private ProcessTarget[] targets = [];

    internal AppMenu(MainWindow owner, string name, string exe, Action configure)
    {
        InitializeComponent();
        Palette.Apply(this);
        this.owner = owner;
        this.exe = exe;
        Tag = name;
        Status = "Проверка процессов…";
        Limits.IsEnabled = CopyPath.IsEnabled = !string.IsNullOrWhiteSpace(exe);
        Report.Click += (_, _) => owner.OpenReportFor(name,exe);
        Limits.Click += (_, _) => configure();
        CopyPath.Click += (_, _) =>
        {
            try { Clipboard.SetText(exe); }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(owner, "Буфер обмена занят. Попробуйте ещё раз.", "БайтДозор");
            }
        };
        Terminate.Click += Terminate_Click;
        Opened += async (_, _) => await RefreshTargetsAsync();
    }

    internal async Task RefreshTargetsAsync()
    {
        if (!ProcessActions.CanInspect(exe))
        {
            Status = string.IsNullOrWhiteSpace(exe) ? "Путь к файлу неизвестен" : "Завершение недоступно";
            return;
        }
        try
        {
            targets = await Task.Run(() => ProcessActions.Find(exe));
            Status = targets.Length switch
            {
                0 => "Нет доступных процессов",
                1 => $"Запущен   ·   PID {targets[0].Pid}",
                _ => $"Доступно процессов: {targets.Length}"
            };
            Terminate.IsEnabled = targets.Length > 0;
        }
        catch (Exception)
        {
            Status = "Не удалось проверить процессы";
        }
    }

    private async void Terminate_Click(object sender, RoutedEventArgs e)
    {
        if (targets.Length == 0) return;
        var dialog = new EndProcessWindow(targets) { Owner = owner };
        if (dialog.ShowDialog() != true || dialog.Selected is not { } target) return;
        try
        {
            if (!await Task.Run(() => ProcessActions.End(target)) && owner.IsVisible)
                MessageBox.Show(owner, "Процесс уже завершён или изменился. Откройте меню заново.", "БайтДозор");
        }
        catch (Exception ex)
        {
            if (owner.IsVisible)
                MessageBox.Show(owner, "Не удалось завершить процесс. " + ex.Message, "БайтДозор",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

public partial class MainWindow
{
    private void AppGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source ||
            ItemsControl.ContainerFromElement(AppGrid, source) is not DataGridRow row) return;
        e.Handled = true;
        ShowAppMenu(row, e.CursorLeft < 0 ? new Point(16, row.ActualHeight) :
            System.Windows.Input.Mouse.GetPosition(row));
    }

    private void AppMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button) ShowAppMenu(button, new Point(0, button.ActualHeight));
    }

    private void ShowAppMenu(FrameworkElement origin, Point point)
    {
        if (origin.DataContext is not AppView app) return;
        var anchor = origin.TranslatePoint(point, AppGrid);
        AppGrid.SelectedItem = app;
        // The grid refreshes every two seconds. Capture the original row and anchor to the grid.
        var menu = new AppMenu(this, app.App, app.Exe, () => Configure(app.Exe))
        {
            PlacementTarget = AppGrid,
            Placement = PlacementMode.RelativePoint,
            HorizontalOffset = anchor.X,
            VerticalOffset = anchor.Y
        };
        menu.IsOpen = true;
    }
}
