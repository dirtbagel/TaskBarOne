using System.ComponentModel;
using System.Windows.Threading;
using Windows.Networking.Connectivity;

namespace TaskBarOne.Status;

/// <summary>Internet connection type, Wi-Fi strength and name, updated when Windows reports a change.</summary>
public sealed class NetworkStatus : INotifyPropertyChanged, IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    public NetworkStatus()
    {
        NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
        Refresh();
    }

    public enum Kind { Offline, LocalOnly, Ethernet, WiFi }

    public Kind Connection { get; private set; }
    public int SignalBars { get; private set; } // 0–5, Wi-Fi only
    public string Name { get; private set; } = "";

    /// <summary>Main glyph. For Wi-Fi this is the bars actually lit; <see cref="WifiBackGlyph"/> draws the rest dimmed.</summary>
    public string Glyph => Connection switch
    {
        Kind.WiFi => SignalBars switch { >= 4 => "", 3 => "", 2 => "", _ => "" },
        Kind.Ethernet => "",
        _ => "",
    };

    public bool IsWifi => Connection == Kind.WiFi;
    public string WifiBackGlyph => "";

    public string ToolTipText => Connection switch
    {
        Kind.WiFi => $"{Name}\nInternet access",
        Kind.Ethernet => $"{Name}\nInternet access",
        Kind.LocalOnly => $"{Name}\nNo internet",
        _ => "Not connected",
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Dispose() => NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged;

    // Raised on a background thread.
    private void OnNetworkStatusChanged(object sender) => _dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null)
            {
                Connection = Kind.Offline;
                Name = "";
                SignalBars = 0;
            }
            else
            {
                var level = profile.GetNetworkConnectivityLevel();
                Name = profile.IsWlanConnectionProfile
                    ? profile.WlanConnectionProfileDetails.GetConnectedSsid()
                    : profile.ProfileName;
                SignalBars = profile.GetSignalBars() ?? 0;
                Connection = level != NetworkConnectivityLevel.InternetAccess ? Kind.LocalOnly
                    : profile.IsWlanConnectionProfile ? Kind.WiFi
                    : Kind.Ethernet;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't read network status", ex);
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }
}
