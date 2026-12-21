using System.IO;
using System.Windows;
using Teamspeak6Overlay.Core;

namespace Teamspeak6Overlay.Setup;

internal partial class SetupWindow : Window
{
    private bool syncing = true;
    private string chosen = Program.Language();
    private readonly string original = Program.Language();

    public SetupWindow()
    {
        InitializeComponent();
        Folder.Text = Program.AppFolder;
        Folder.ToolTip = Program.AppFolder;
        Follow.IsChecked = Program.DefaultFollow;
        if (!File.Exists(Program.Hud)) RemoveButton.Visibility = Visibility.Collapsed;
        LanguageList.Items.Add(L.T("AutoLanguage"));
        foreach (var item in L.Languages) LanguageList.Items.Add(item.Name);
        LanguageList.SelectedIndex = Array.FindIndex(L.Languages, x => x.Code == chosen) + 1;
        Translate();
    }

    private void Translate()
    {
        syncing = true;
        L.Select(chosen);
        foreach (var pair in L.Items) Resources["i." + pair.Key] = pair.Value;
        LanguageList.Items[0] = L.T("AutoLanguage");
        LanguageList.SelectedIndex = Array.FindIndex(L.Languages, x => x.Code == chosen) + 1;
        if (Program.Installed)
        {
            Description.Text = L.T("UpdateHint");
            InstallButton.Content = L.T("Update");
        }
        syncing = false;
    }

    private void LanguageChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (syncing || LanguageList.SelectedIndex < 0) return;
        chosen = LanguageList.SelectedIndex == 0 ? "" : L.Languages[LanguageList.SelectedIndex - 1].Code;
        Translate();
    }

    private void Install(object sender, RoutedEventArgs e)
    {
        try
        {
            bool follow = Follow.IsChecked == true;
            Program.Install(false, follow, chosen == original ? null : chosen);
            Program.Start(Program.Hud);
            if (follow) Program.Start(Path.Combine(Program.AppFolder, "Teamspeak6Overlay.Watcher.exe"));
            Close();
        }
        catch (Exception ex) { Error(ex); }
    }

    private void Uninstall(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, L.T("RemovePrompt"),
                L.T("Remove"), MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        bool removeData = MessageBox.Show(this, L.T("DataPrompt"),
            L.T("DataTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        try
        {
            Program.Remove(removeData);
            MessageBox.Show(this, L.T("Removed"), "Teamspeak6Overlay", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }
        catch (Exception ex) { Error(ex); }
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void Error(Exception ex) => MessageBox.Show(this, ex.Message, L.T("Failed"), MessageBoxButton.OK, MessageBoxImage.Warning);
}
