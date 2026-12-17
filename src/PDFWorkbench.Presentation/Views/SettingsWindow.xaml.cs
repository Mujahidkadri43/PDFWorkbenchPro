using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace PDFWorkbench.Presentation.Views;

/// <summary>Cloud credential settings. Values are read back by MainWindowViewModel on Save.</summary>
public partial class SettingsWindow : Window
{
    public string OneDriveClientId => OneDriveClientIdBox.Text.Trim();
    public string OneDriveTenantId =>
        string.IsNullOrWhiteSpace(OneDriveTenantBox.Text) ? "common" : OneDriveTenantBox.Text.Trim();
    public string GoogleClientId => GoogleClientIdBox.Text.Trim();
    public string GoogleClientSecret => GoogleClientSecretBox.Password;
    public string DropboxAppKey => DropboxAppKeyBox.Text.Trim();

    public SettingsWindow(string oneDriveClientId, string oneDriveTenantId,
        string googleClientId, string googleClientSecret, string dropboxAppKey)
    {
        InitializeComponent();
        OneDriveClientIdBox.Text = oneDriveClientId;
        OneDriveTenantBox.Text = oneDriveTenantId;
        GoogleClientIdBox.Text = googleClientId;
        GoogleClientSecretBox.Password = googleClientSecret;
        DropboxAppKeyBox.Text = dropboxAppKey;
    }

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
