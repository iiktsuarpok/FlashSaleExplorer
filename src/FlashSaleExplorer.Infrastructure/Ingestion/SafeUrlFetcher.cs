using System.Net;
using System.Net.Sockets;

namespace FlashSaleExplorer.Infrastructure.Ingestion;

public sealed record UrlFetchResult(byte[] Content, string ContentType, Uri FinalUri);

public interface IUrlFetcher
{
    Task<UrlFetchResult> FetchAsync(Uri uri, CancellationToken cancellationToken);
}

public sealed class SafeUrlFetcher : IUrlFetcher
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
    private const int MaxRedirects = 5;
    private static readonly HashSet<string> SensitiveQueryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "access_token", "api_key", "apikey", "auth", "authorization", "cookie", "credential",
        "key", "password", "secret", "session", "sessionid", "sig", "signature", "token"
    };

    public async Task<UrlFetchResult> FetchAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        var current = uri;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            ValidateUri(current);
            if (!visited.Add(current.AbsoluteUri))
            {
                throw new UrlSubmissionException("The submitted URL redirects in a loop.");
            }

            _ = await ResolvePublicAddressesAsync(current, timeout.Token);
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                ConnectTimeout = RequestTimeout,
                MaxResponseHeadersLength = 32,
                ConnectCallback = async (context, token) =>
                {
                    var addresses = await ResolvePublicAddressesAsync(
                        new UriBuilder(current.Scheme, context.DnsEndPoint.Host, context.DnsEndPoint.Port).Uri,
                        token);
                    Exception? lastError = null;
                    foreach (var address in addresses)
                    {
                        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                        try
                        {
                            await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token);
                            return new NetworkStream(socket, ownsSocket: true);
                        }
                        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
                        {
                            socket.Dispose();
                            lastError = exception;
                            if (exception is OperationCanceledException) throw;
                        }
                    }
                    throw new UrlSubmissionException("Could not connect to the submitted URL.", lastError);
                }
            };

            using var client = new HttpClient(handler, disposeHandler: false)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd("FlashSaleExplorer/1.0");
            request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml");
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            if (IsRedirect(response.StatusCode))
            {
                if (hop == MaxRedirects)
                {
                    throw new UrlSubmissionException("The submitted URL exceeds the redirect limit.");
                }
                var location = response.Headers.Location;
                if (location is null)
                {
                    throw new UrlSubmissionException("The submitted URL returned a redirect without a destination.");
                }
                current = ValidateRedirect(current, location);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new UrlSubmissionException($"The submitted URL returned HTTP {(int)response.StatusCode}.");
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
            if (mediaType is not ("text/html" or "application/xhtml+xml"))
            {
                throw new UrlSubmissionException("Only HTML pages can be submitted by URL.");
            }
            if (response.Content.Headers.ContentLength is > FileIngestionProcessor.MaxFileSizeBytes)
            {
                throw new UrlSubmissionException("The submitted page exceeds the 5 MB limit.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, timeout.Token);
                if (read == 0) break;
                if (buffer.Length + read > FileIngestionProcessor.MaxFileSizeBytes)
                {
                    throw new UrlSubmissionException("The submitted page exceeds the 5 MB limit.");
                }
                await buffer.WriteAsync(chunk.AsMemory(0, read), timeout.Token);
            }

            return new UrlFetchResult(buffer.ToArray(), mediaType, current);
        }

        throw new UrlSubmissionException("The submitted URL could not be retrieved.");
    }

    public static void ValidateUri(Uri uri)
    {
        if (!uri.IsAbsoluteUri
            || uri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Fragment)
            || uri.Port != (uri.Scheme == Uri.UriSchemeHttps ? 443 : 80))
        {
            throw new UrlSubmissionException("URL must be an absolute HTTP or HTTPS address on the standard port.");
        }
        if (HasSensitiveQueryParameter(uri))
        {
            throw new UrlSubmissionException("URLs containing credential-like query parameters are not allowed.");
        }

        if (string.IsNullOrWhiteSpace(uri.Host)
            || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            throw new UrlSubmissionException("Local and reserved hostnames are not allowed.");
        }
        if (IPAddress.TryParse(uri.Host, out var address) && !IsPublicAddress(address))
        {
            throw new UrlSubmissionException("The submitted URL resolves to a non-public IP address.");
        }
    }

    public static Uri ValidateRedirect(Uri currentUri, Uri location)
    {
        var redirectUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
        ValidateUri(redirectUri);
        return redirectUri;
    }

    public static bool HasSensitiveQueryParameter(Uri uri)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            var key = separator < 0 ? part : part[..separator];
            var decodedKey = Uri.UnescapeDataString(key.Replace('+', ' '));
            if (SensitiveQueryNames.Contains(decodedKey))
            {
                return true;
            }
        }
        return false;
    }

    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0
                || b[0] == 10
                || b[0] == 127
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && (b[1] == 168
                    || (b[1] == 0 && b[2] == 0)
                    || (b[1] == 0 && b[2] == 2)
                    || (b[1] == 88 && b[2] == 99)))
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19
                    || (b[1] == 51 && b[2] == 100)))
                || (b[0] == 203 && b[1] == 0 && b[2] == 113)
                || b[0] >= 224);
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }
        if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
            || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6None)
            || IPAddress.IsLoopback(address))
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        var globalUnicast = (bytes[0] & 0xE0) == 0x20;
        var documentation = bytes[0] == 0x20 && bytes[1] == 0x01
            && bytes[2] == 0x0D && bytes[3] == 0xB8;
        var transition = bytes[0] == 0x20 && bytes[1] == 0x02;
        var reserved2001 = bytes[0] == 0x20 && bytes[1] == 0x01 && (bytes[2] & 0xFE) == 0;
        return globalUnicast && !documentation && !transition && !reserved2001;
    }

    private static async Task<IPAddress[]> ResolvePublicAddressesAsync(Uri uri, CancellationToken cancellationToken)
    {
        ValidateUri(uri);
        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.Host, out var literal))
        {
            addresses = [literal];
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, cancellationToken);
            }
            catch (SocketException exception)
            {
                throw new UrlSubmissionException("The submitted URL hostname could not be resolved.", exception);
            }
        }

        if (addresses.Length == 0 || addresses.Any(address => !IsPublicAddress(address)))
        {
            throw new UrlSubmissionException("The submitted URL resolves to a non-public IP address.");
        }
        return addresses;
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Redirect
            or HttpStatusCode.RedirectMethod
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;
}

public sealed class UrlSubmissionException(string message, Exception? innerException = null)
    : Exception(message, innerException);
