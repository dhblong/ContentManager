using System.Net;
using System.Net.Sockets;

namespace ContentManager.Crawler.Services;

public sealed class PublicWebAddressPolicy
{
    public async Task EnsurePublicAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        if (!CrawlUrlNormalizer.IsHttpUri(uri))
        {
            throw new InvalidOperationException("Chỉ hỗ trợ URL HTTP hoặc HTTPS hợp lệ.");
        }

        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.DnsSafeHost, out var address))
        {
            addresses = [address];
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, cancellationToken);
            }
            catch (SocketException exception)
            {
                throw new InvalidOperationException($"Không phân giải được tên miền {uri.DnsSafeHost}.", exception);
            }
        }

        if (addresses.Length == 0 || addresses.Any(IsNonPublicAddress))
        {
            throw new InvalidOperationException(
                "Crawler chỉ truy cập địa chỉ IP công khai; địa chỉ cục bộ hoặc mạng riêng bị từ chối.");
        }
    }

    private static bool IsNonPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            return IsNonPublicAddress(address.MapToIPv4());
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var first = bytes[0];
            var second = bytes[1];
            return first == 0
                || first == 10
                || first == 127
                || (first == 169 && second == 254)
                || (first == 172 && second is >= 16 and <= 31)
                || (first == 192 && second == 168)
                || (first == 100 && second is >= 64 and <= 127)
                || first >= 224
                || (first == 192 && second == 0)
                || (first == 198 && second is 18 or 19)
                || (first == 198 && second == 51 && bytes[2] == 100)
                || (first == 203 && second == 0 && bytes[2] == 113);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return IPAddress.IPv6Any.Equals(address)
                || IPAddress.IPv6Loopback.Equals(address)
                || address.IsIPv6LinkLocal
                || address.IsIPv6SiteLocal
                || address.IsIPv6Multicast
                || (bytes[0] & 0xFE) == 0xFC
                || (bytes[0] & 0xE0) != 0x20
                || (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8);
        }

        return true;
    }
}
