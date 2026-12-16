using System.Net;

namespace FrameForge.Server;

public static class ServerTransportPolicy
{
    public static bool RequiresHttps(IPAddress? remoteAddress)
    {
        if (remoteAddress is null)
        {
            return true;
        }

        var normalizedAddress = remoteAddress.IsIPv4MappedToIPv6
            ? remoteAddress.MapToIPv4()
            : remoteAddress;
        return !IPAddress.IsLoopback(normalizedAddress);
    }

    public static bool IsRequestAllowed(bool isHttps, IPAddress? remoteAddress) =>
        isHttps || !RequiresHttps(remoteAddress);
}
