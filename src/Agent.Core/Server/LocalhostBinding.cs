using System.Net;

namespace Agent.Core.Server;

public sealed record LocalhostBinding(Uri Url)
{
    public static bool TryParse(string value, out LocalhostBinding? binding, out string? error)
    {
        binding = null;
        error = null;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            error = "Listen URL must be an absolute URL.";
            return false;
        }

        if (uri.Scheme is not "http" and not "https")
        {
            error = "Listen URL must use http or https.";
            return false;
        }

        if (!IsLoopbackHost(uri.Host))
        {
            error = "Server may bind only to localhost, 127.0.0.1, or ::1.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(uri.AbsolutePath) && uri.AbsolutePath != "/")
        {
            error = "Listen URL must not include a path.";
            return false;
        }

        binding = new LocalhostBinding(uri);
        return true;
    }

    private static bool IsLoopbackHost(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }
}
