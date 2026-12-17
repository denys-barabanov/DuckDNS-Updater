using DuckDNS.Characterization.Tests.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace DuckDNS.Characterization.Tests;

public sealed class UpdateRequestTests : IDisposable
{
    #region Fields

    private readonly FakeHttpServer _server = new();

    #endregion Fields

    #region Test Methods

    [Fact]
    public void SingleDomain_SendsDomainAndTokenWithEmptyAddresses()
    {
        _server.Respond("/update", "OK");
        var ddns = new DDns { Domain = "mydomain", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal("/update?domains=mydomain&token=" + TestTokens.Plain + "&ip=&ipv6=", request.RawUrl);
    }

    [Fact]
    public void SingleDomain_ResponseKO_ReportsFailed()
    {
        _server.Respond("/update", "KO");
        var ddns = new DDns { Domain = "mydomain", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Equal(["Failed"], messages);
    }

    /// <summary>
    /// The whole body must equal "OK", so a verbose response ("OK\n...") counts as a failure.
    /// </summary>
    [Fact]
    public void SingleDomain_VerboseResponse_ReportsFailed()
    {
        _server.Respond("/update", "OK\n1.2.3.4\n\nUPDATED");
        var ddns = new DDns { Domain = "mydomain", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Equal(["Failed"], messages);
    }

    [Fact]
    public void SingleDomain_ServerUnreachable_ReportsExceptionWithoutToken()
    {
        int freePort = FakeHttpServer.GetFreePort();
        string template = "http://127.0.0.1:" + freePort + "/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>";
        var ddns = new DDns { Domain = "mydomain", Token = TestTokens.Plain, ServiceURL = template };
        var messages = new List<string>();

        ddns.Update(messages);

        string message = Assert.Single(messages);
        Assert.StartsWith("WebException: ", message);
        Assert.DoesNotContain(TestTokens.Plain, message);
    }

    [Fact]
    public void MultiDomain_SendsOneRequestPerDomainInOrder()
    {
        _server.Respond("/update", "OK");
        var ddns = new DDns { Domain = "*", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        ddns.Domains.Add(new DDnsDomain { Domain = "first", ResolutionMode = DDnsResolutionMode.Server });
        ddns.Domains.Add(new DDnsDomain { Domain = "second", ResolutionMode = DDnsResolutionMode.Server });
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        Assert.Equal(
            [
                "/update?domains=first&token=" + TestTokens.Plain + "&ip=&ipv6=",
                "/update?domains=second&token=" + TestTokens.Plain + "&ip=&ipv6=",
            ],
            _server.Requests.Select(r => r.RawUrl));
    }

    [Fact]
    public void MultiDomain_ResponseKO_ReportsDomainFailed()
    {
        _server.Respond("/update", "KO");
        var ddns = new DDns { Domain = "*", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        ddns.Domains.Add(new DDnsDomain { Domain = "first", ResolutionMode = DDnsResolutionMode.Server });
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Equal(["first: Failed"], messages);
    }

    [Fact]
    public void MultiDomain_NoDomains_SendsNothing()
    {
        var ddns = new DDns { Domain = "*", Token = TestTokens.Plain, ServiceURL = _server.UpdateUrlTemplate };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public void Template_IsFilledByPlainTextReplacement()
    {
        _server.Respond("/custom", "OK");
        string template = _server.BaseUrl + "custom?t=<TKN>&d=<DOM>&again=<DOM>";
        var ddns = new DDns { Domain = "my domain", Token = TestTokens.Plain, ServiceURL = template };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal("/custom?t=" + TestTokens.Plain + "&d=my%20domain&again=my%20domain", request.RawUrl);
    }

    #endregion Test Methods

    #region Helper Methods

    public void Dispose()
    {
        _server.Dispose();
    }

    #endregion Helper Methods
}