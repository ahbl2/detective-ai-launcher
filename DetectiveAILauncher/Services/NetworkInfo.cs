using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;

namespace DetectiveAILauncher.Services;

public static class NetworkInfo
{
    /// <summary>
    /// Get the primary IPv4 address for LAN (first non-loopback, non-link-local).
    /// </summary>
    public static string GetDetectedIPv4()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                var props = ni.GetIPProperties();
                var addr = props.UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork &&
                                         !IPAddress.IsLoopback(a.Address) &&
                                         !a.Address.ToString().StartsWith("169.254."));
                if (addr?.Address != null)
                    return addr.Address.ToString();
            }
        }
        catch { }

        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
            socket.Connect("8.8.8.8", 65530);
            if (socket.LocalEndPoint is IPEndPoint ep)
                return ep.Address.ToString();
        }
        catch { }

        return "127.0.0.1";
    }

    /// <summary>
    /// Check if a TCP port is listening.
    /// </summary>
    public static bool IsPortListening(int port, string? host = null)
    {
        host ??= "127.0.0.1";
        try
        {
            using var client = new TcpClient();
            client.ConnectAsync(host, port).Wait(TimeSpan.FromSeconds(2));
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }
}
