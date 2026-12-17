using CommunityToolkit.Mvvm.ComponentModel;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Presentation.ViewModels;

public sealed partial class CloudProviderViewModel : ObservableObject
{
    public ICloudStorageProvider Provider { get; }
    public string Name => Provider.ProviderName;

    [ObservableProperty] private string _statusText = "Not connected";
    [ObservableProperty] private string _accountEmail = string.Empty;
    [ObservableProperty] private bool _isConnected;

    public CloudProviderViewModel(ICloudStorageProvider provider) => Provider = provider;

    public void SetConnected(CloudAccountInfo account)
    {
        IsConnected = true;
        AccountEmail = account.Email;
        StatusText = string.IsNullOrEmpty(account.Email) ? "Connected" : $"Connected as {account.Email}";
    }

    public void SetDisconnected(string status = "Not connected")
    {
        IsConnected = false;
        AccountEmail = string.Empty;
        StatusText = status;
    }
}
