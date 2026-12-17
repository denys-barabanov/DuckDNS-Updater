using DuckDNS.Characterization.Tests.Infrastructure;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Xunit;

namespace DuckDNS.Characterization.Tests;

// The IP file lives in a TempCurrentDirectory, which changes the current directory of the process.
[Collection(ProcessStateCollection.Name)]
public sealed class IpResolutionTests : IDisposable
{
    #region Fields

    private readonly TempCurrentDirectory _dir = new();
    private readonly FakeHttpServer _server = new();

    #endregion Fields

    #region Constructors

    public IpResolutionTests()
    {
        _server.Respond("/update", "OK");
    }

    #endregion Constructors

    #region Properties

    private string IpFilePath => Path.Combine(_dir.Path, "ip.txt");

    #endregion Properties

    #region Test Methods

    [Fact]
    public void Server_SendsEmptyAddresses()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Server, null);

        Assert.Empty(messages);
        Assert.Equal("ip=&ipv6=", query);
    }

    [Fact]
    public void Fixed_IPv4_SendsIp()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Fixed, "1.2.3.4");

        Assert.Empty(messages);
        Assert.Equal("ip=1.2.3.4&ipv6=", query);
    }

    [Fact]
    public void Fixed_IPv6_SendsIpv6()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Fixed, "2001:db8::1");

        Assert.Empty(messages);
        Assert.Equal("ip=&ipv6=2001:db8::1", query);
    }

    [Fact]
    public void Fixed_InvalidAddress_ReportsFormatExceptionAndSendsNothing()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Fixed, "not-an-ip");

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: FormatException: ", message);
        Assert.Null(query);
    }

    [Fact]
    public void Host_Localhost_SendsLoopbackAddresses()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Host, "localhost");

        Assert.Empty(messages);
        Assert.Equal("ip=127.0.0.1&ipv6=::1", query);
    }

    /// <summary>
    /// Local mode depends on the adapters of the machine, so only the shape of the request is checked.
    /// </summary>
    [Fact]
    public void Local_SendsAnAddressOfThisComputer()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Local, null);

        Assert.Empty(messages);
        Assert.StartsWith("ip=", query);
        Assert.Contains("&ipv6=", query);
    }

    [Fact]
    public void WebService_Url_SendsReturnedAddress()
    {
        _server.Respond("/ip", "9.9.9.9");
        string url = _server.BaseUrl + "ip";

        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, url);

        Assert.Empty(messages);
        Assert.Equal("ip=9.9.9.9&ipv6=", query);
    }

    [Fact]
    public void WebService_FilePath_SendsAddressFromFile()
    {
        File.WriteAllText(IpFilePath, "5.6.7.8");

        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, IpFilePath);

        Assert.Empty(messages);
        Assert.Equal("ip=5.6.7.8&ipv6=", query);
    }

    /// <summary>
    /// D-4: the response is parsed as is, so a trailing newline fails.
    /// </summary>
    [Fact]
    public void WebService_TrailingNewline_ReportsFormatExceptionAndSendsNothing()
    {
        File.WriteAllText(IpFilePath, "5.6.7.8\r\n");

        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, IpFilePath);

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: FormatException: ", message);
        Assert.Null(query);
    }

    /// <summary>
    /// FR-3: with BindIP the request leaves from the given local address.
    /// </summary>
    [Fact]
    public void BindIP_SendsRequestFromThatAddress()
    {
        var domain = new DDnsDomain { Domain = "mydomain", ResolutionMode = DDnsResolutionMode.Server, BindIP = "127.0.0.2" };

        List<string> messages = Update(domain);

        Assert.Empty(messages);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal(IPAddress.Parse("127.0.0.2"), request.RemoteAddress);
    }

    /// <summary>
    /// With BindIP only the first line of the response is read, so a verbose response
    /// counts as success here, unlike the request without BindIP.
    /// </summary>
    [Fact]
    public void BindIP_VerboseResponse_CountsAsSuccess()
    {
        _server.Respond("/update", "OK\n1.2.3.4\n\nUPDATED");
        var domain = new DDnsDomain { Domain = "mydomain", ResolutionMode = DDnsResolutionMode.Server, BindIP = "127.0.0.1" };

        List<string> messages = Update(domain);

        Assert.Empty(messages);
    }

    #endregion Test Methods

    #region Helper Methods

    public void Dispose()
    {
        _server.Dispose();
        _dir.Dispose();
    }

    private (List<string> Messages, string Query) UpdateOne(DDnsResolutionMode mode, string value)
    {
        var domain = new DDnsDomain { Domain = "mydomain", ResolutionMode = mode, ResolutionValue = value };
        List<string> messages = Update(domain);

        string query = null;
        foreach (RecordedRequest request in _server.Requests)
        {
            const string prefix = "/update?domains=mydomain&token=" + TestTokens.Plain + "&";
            if (request.RawUrl.StartsWith(prefix, StringComparison.Ordinal))
                query = request.RawUrl.Substring(prefix.Length);
        }
        return (messages, query);
    }

    private List<string> Update(DDnsDomain domain)
    {
        var ddns = new DDns { Domain = "*", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        ddns.Domains.Add(domain);
        var messages = new List<string>();
        ddns.Update(messages);
        return messages;
    }

    #endregion Helper Methods
}