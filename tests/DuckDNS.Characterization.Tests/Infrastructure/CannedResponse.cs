namespace DuckDNS.Characterization.Tests.Infrastructure;

internal sealed class CannedResponse
{
    public CannedResponse(string status, string body, string location)
    {
        Status = status;
        Body = body;
        Location = location;
    }

    public string Status { get; }

    public string Body { get; }

    /// <summary>
    /// The target of a redirect, or null.
    /// </summary>
    public string Location { get; }
}