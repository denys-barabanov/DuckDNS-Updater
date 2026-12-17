using System.Net;

namespace DuckDNS.Characterization.Tests.Infrastructure;

internal sealed class RecordedRequest
{
    public RecordedRequest(string rawUrl, IPAddress remoteAddress)
    {
        RawUrl = rawUrl;
        RemoteAddress = remoteAddress;
    }

    /// <summary>
    /// Path and query exactly as sent by the client.
    /// </summary>
    public string RawUrl { get; }

    public IPAddress RemoteAddress { get; }
}