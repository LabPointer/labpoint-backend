using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Services;

public class FrontendSettings
{
    /// <summary>
    /// URL base do frontend. Se vazio ou "auto", detecta o IP local da rede (LAN) automaticamente
    /// com fallback para http://localhost.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    public string ResolveUrl(string? requestOrigin = null)
    {
        var configured = Url?.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(configured)
            && !string.Equals(configured, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return configured;
        }

        if (!string.IsNullOrWhiteSpace(requestOrigin)
            && Uri.TryCreate(requestOrigin, UriKind.Absolute, out var originUri)
            && !originUri.IsLoopback)
        {
            return originUri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        }

        var localIp = GetLocalLanIpv4();
        return localIp is not null ? $"http://{localIp}" : "http://localhost";
    }

    private static string? GetLocalLanIpv4()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up
                    || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var props = nic.GetIPProperties();
                if (props.GatewayAddresses.Count == 0)
                    continue;

                foreach (var addr in props.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(addr.Address))
                    {
                        return addr.Address.ToString();
                    }
                }
            }
        }
        catch
        {
            // Fallback to localhost if network enumeration fails.
        }

        return null;
    }
}
