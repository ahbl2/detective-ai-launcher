using System.Windows;

namespace DetectiveAILauncher;

public partial class VersionCheckWindow
{
    public VersionCheckWindow()
    {
        InitializeComponent();
    }

    public void SetResults(System.Collections.IEnumerable items)
    {
        VersionGrid.ItemsSource = items;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
