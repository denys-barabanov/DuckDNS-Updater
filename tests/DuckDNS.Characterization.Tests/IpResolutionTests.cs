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

    [Theory]
    [InlineData("not-an-ip")]
    [InlineData("999.1.1.1")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.a.3.4")]
    [InlineData("1.2.3.-4")]
    [InlineData("2001:db8::zz")]
    [InlineData("2001:db8:::1")]
    [InlineData("1:2:3:4:5:6:7:8:9")]
    public void Fixed_InvalidAddress_ReportsFormatExceptionAndSendsNothing(string value)
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Fixed, value);

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: FormatException: ", message);
        Assert.Null(query);
    }

    /// <summary>
    /// The address is checked with IPAddress.Parse, but the text is sent as it was written,
    /// so short and octal IPv4 forms that Parse accepts reach Duck DNS unchanged.
    /// </summary>
    [Theory]
    [InlineData("1")]
    [InlineData("1.2.3")]
    [InlineData("010.0.0.1")]
    public void Fixed_UnusualIPv4Form_IsSentAsWritten(string value)
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Fixed, value);

        Assert.Empty(messages);
        string expectedQuery = "ip=" + value + "&ipv6=";
        Assert.Equal(expectedQuery, query);
    }

    /// <summary>
    /// An IPv4-mapped IPv6 address belongs to the IPv6 family, so it goes to the ipv6 parameter.
    /// </summary>
    [Fact]
    public void Fixed_IPv4MappedIPv6_IsSentAsIpv6()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Fixed, "::ffff:1.2.3.4");

        Assert.Empty(messages);
        Assert.Equal("ip=&ipv6=::ffff:1.2.3.4", query);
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
    /// D-4: the text from the URL or the file is parsed as is, so a trailing newline fails.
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
        var domain = new DDnsDomain
        {
            Domain = "mydomain",
            ResolutionMode = DDnsResolutionMode.Server,
            BindIP = "127.0.0.1",
        };

        List<string> messages = Update(domain);

        Assert.Empty(messages);
    }

    /// <summary>
    /// An empty host name makes Dns.GetHostEntry return the addresses of this computer,
    /// so Host mode with an empty value behaves like Local mode.
    /// </summary>
    [Fact]
    public void Host_Empty_BehavesLikeLocal()
    {
        (_, string localQuery) = UpdateOne(DDnsResolutionMode.Local, null);

        (List<string> messages, string hostQuery) = UpdateOne(DDnsResolutionMode.Host, string.Empty);

        Assert.Empty(messages);
        Assert.NotNull(hostQuery);
        Assert.Equal(localQuery, hostQuery);
    }

    [Fact]
    public void Host_Null_ReportsArgumentNullExceptionAndSendsNothing()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Host, null);

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: ArgumentNullException: ", message);
        Assert.Null(query);
    }

    [Fact]
    public void Host_UnknownName_ReportsSocketExceptionAndSendsNothing()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.Host, "nonexistent.invalid");

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: SocketException: ", message);
        Assert.Null(query);
    }

    [Fact]
    public void WebService_ErrorStatus_ReportsWebExceptionAndSendsNothing()
    {
        string url = _server.BaseUrl + "missing";

        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, url);

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: WebException: ", message);
        Assert.Null(query);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" 9.9.9.9")]
    public void WebService_EmptyOrPaddedResponse_ReportsFormatExceptionAndSendsNothing(string body)
    {
        _server.Respond("/ip", body);
        string url = _server.BaseUrl + "ip";

        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, url);

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: FormatException: ", message);
        Assert.Null(query);
    }

    [Fact]
    public void WebService_IPv6Response_SendsIpv6()
    {
        _server.Respond("/ip", "2001:db8::1");
        string url = _server.BaseUrl + "ip";

        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, url);

        Assert.Empty(messages);
        Assert.Equal("ip=&ipv6=2001:db8::1", query);
    }

    [Fact]
    public void WebService_MissingFile_ReportsWebExceptionAndSendsNothing()
    {
        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, IpFilePath);

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: WebException: ", message);
        Assert.Null(query);
    }

    /// <summary>
    /// A relative path is resolved against the current directory of the process.
    /// </summary>
    [Fact]
    public void WebService_RelativeFilePath_IsReadFromCurrentDirectory()
    {
        File.WriteAllText(IpFilePath, "5.6.7.8");

        (List<string> messages, string query) = UpdateOne(DDnsResolutionMode.WebService, "ip.txt");

        Assert.Empty(messages);
        Assert.Equal("ip=5.6.7.8&ipv6=", query);
    }

    /// <summary>
    /// An error in one domain is reported and the next domain is still updated.
    /// </summary>
    [Fact]
    public void MultiDomain_ErrorInOneDomain_DoesNotStopTheNext()
    {
        var ddns = new DDns { Domain = "*", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        ddns.Domains.Add(new DDnsDomain { Domain = "broken", ResolutionMode = DDnsResolutionMode.Fixed, ResolutionValue = "not-an-ip" });
        ddns.Domains.Add(new DDnsDomain { Domain = "working", ResolutionMode = DDnsResolutionMode.Server });
        var messages = new List<string>();

        ddns.Update(messages);

        string message = Assert.Single(messages);
        Assert.StartsWith("broken: FormatException: ", message);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal("/update?domains=working&token=" + TestTokens.Plain + "&ip=&ipv6=", request.RawUrl);
    }

    /// <summary>
    /// A mode the enum does not define, which a config file can hold as a number, is reported and not sent.
    /// </summary>
    [Fact]
    public void UndefinedMode_ReportsNotImplementedAndSendsNothing()
    {
        (List<string> messages, string query) = UpdateOne((DDnsResolutionMode)99, null);

        Assert.Equal(["mydomain: Exception: Resolution mode not implemented"], messages);
        Assert.Null(query);
    }

    [Fact]
    public void BindIP_InvalidAddress_ReportsErrorAndSendsNothing()
    {
        var domain = new DDnsDomain { Domain = "mydomain", ResolutionMode = DDnsResolutionMode.Server, BindIP = "abc" };

        List<string> messages = Update(domain);

        string message = Assert.Single(messages);
        Assert.StartsWith("mydomain: WebException: ", message);
        Assert.Empty(_server.Requests);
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
        var domain = new DDnsDomain
        {
            Domain = "mydomain",
            ResolutionMode = mode,
            ResolutionValue = value,
        };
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
        var ddns = new DDns
        {
            Domain = "*",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        ddns.Domains.Add(domain);
        var messages = new List<string>();
        ddns.Update(messages);
        return messages;
    }

    #endregion Helper Methods
}