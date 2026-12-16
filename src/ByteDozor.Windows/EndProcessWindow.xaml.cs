using System.Windows;
using System.Windows.Controls;

namespace ByteDozor.Windows;

internal partial class EndProcessWindow : Window
{
    internal ProcessTarget? Selected => Instances.SelectedItem as ProcessTarget;

    internal EndProcessWindow(ProcessTarget[] targets)
    {
        InitializeComponent();
        TitleBar.Attach(this);
        FileNameText.Text = Path.GetFileName(targets[0].Exe);
        FilePathText.Text = targets[0].Exe;
        FilePathText.ToolTip = FilePathText.Text;
        Instances.ItemsSource = targets;
        if (targets.Length == 1)
        {
            Prompt.Text = "Процесс и время запуска";
            Instances.SelectedIndex = 0;
        }
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void Instance_Changed(object sender, SelectionChangedEventArgs e)
    {
        EndButton.IsEnabled = Selected != null;
    }

    private void End_Click(object sender, RoutedEventArgs e)
    {
        if (Selected != null) DialogResult = true;
    }
}
