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
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate
        };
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
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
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
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Equal(["Failed"], messages);
    }

    [Fact]
    public void SingleDomain_ServerUnreachable_ReportsExceptionWithoutToken()
    {
        int freePort = FakeHttpServer.GetFreePort();
        string template = "http://127.0.0.1:" + freePort + "/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>";
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = template,
        };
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
        var ddns = new DDns
        {
            Domain = "*",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        ddns.Domains.Add(new DDnsDomain
        {
            Domain = "first",
            ResolutionMode = DDnsResolutionMode.Server,
        });
        ddns.Domains.Add(new DDnsDomain
        {
            Domain = "second",
            ResolutionMode = DDnsResolutionMode.Server,
        });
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
        var ddns = new DDns
        {
            Domain = "*",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        ddns.Domains.Add(new DDnsDomain
        {
            Domain = "first",
            ResolutionMode = DDnsResolutionMode.Server,
        });
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Equal(["first: Failed"], messages);
    }

    [Fact]
    public void MultiDomain_NoDomains_SendsNothing()
    {
        var ddns = new DDns
        {
            Domain = "*",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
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
        var ddns = new DDns
        {
            Domain = "my domain",
            Token = TestTokens.Plain,
            ServiceURL = template,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal("/custom?t=" + TestTokens.Plain + "&d=my%20domain&again=my%20domain", request.RawUrl);
    }

    /// <summary>
    /// The domain goes into the URL by plain text replacement, without escaping by the application:
    /// characters with a meaning in a URL change the request. The URL parser of .NET escapes
    /// what it must and decodes some escapes on its own: "%41" arrives as "A".
    /// </summary>
    [Theory]
    [InlineData("a&b", "/update?domains=a&b&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a=b", "/update?domains=a=b&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a?b", "/update?domains=a?b&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a+b", "/update?domains=a+b&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a,b", "/update?domains=a,b&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a%b", "/update?domains=a%25b&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a%41", "/update?domains=aA&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a#b", "/update?domains=a")]
    [InlineData("a★b", "/update?domains=a%E2%98%85b&token=0123456789abcdef&ip=&ipv6=")]
    [InlineData("a🦆b", "/update?domains=a%F0%9F%A6%86b&token=0123456789abcdef&ip=&ipv6=")]
    public void SingleDomain_SpecialCharacterInDomain_GoesIntoUrlUnescaped(string domain, string expectedRawUrl)
    {
        string rawUrl = SendSingleDomainRequest(domain, TestTokens.Plain);

        Assert.Equal(expectedRawUrl, rawUrl);
    }

    /// <summary>
    /// The token is inserted the same way as the domain. A "#" cuts the rest of the URL off,
    /// so Duck DNS receives a shorter token and no addresses.
    /// </summary>
    [Theory]
    [InlineData("t&k", "/update?domains=mydomain&token=t&k&ip=&ipv6=")]
    [InlineData("t%k", "/update?domains=mydomain&token=t%25k&ip=&ipv6=")]
    [InlineData("t#k", "/update?domains=mydomain&token=t")]
    public void SingleDomain_SpecialCharacterInToken_GoesIntoUrlUnescaped(string token, string expectedRawUrl)
    {
        string rawUrl = SendSingleDomainRequest("mydomain", token);

        Assert.Equal(expectedRawUrl, rawUrl);
    }

    /// <summary>
    /// The placeholders are replaced one after another, the domain first, so a domain that contains
    /// "&lt;TKN&gt;" gets the token inserted into it, while a token that contains "&lt;DOM&gt;" is left as it is.
    /// </summary>
    [Fact]
    public void SingleDomain_PlaceholderInValue_IsReplacedOnlyAfterTheDomain()
    {
        string domainRawUrl = SendSingleDomainRequest("a<TKN>", TestTokens.Plain);
        string tokenRawUrl = SendSingleDomainRequest("mydomain", "t<DOM>");

        Assert.Equal("/update?domains=a0123456789abcdef&token=0123456789abcdef&ip=&ipv6=", domainRawUrl);
        Assert.Equal("/update?domains=mydomain&token=t%3CDOM%3E&ip=&ipv6=", tokenRawUrl);
    }

    /// <summary>
    /// Only a body that is exactly "OK" counts as success: a trailing line break, another case,
    /// a leading space or an empty body is a failure.
    /// </summary>
    [Theory]
    [InlineData("OK\n")]
    [InlineData("OK\r\n")]
    [InlineData("ok")]
    [InlineData(" OK")]
    [InlineData("")]
    public void SingleDomain_AlmostOkResponse_ReportsFailed(string body)
    {
        _server.Respond("/update", body);
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Equal(["Failed"], messages);
    }

    /// <summary>
    /// An error status is reported as an exception even when the body is "OK", and the message
    /// does not contain the token (NFR-3).
    /// </summary>
    [Theory]
    [InlineData("500 Internal Server Error")]
    [InlineData("404 Not Found")]
    public void SingleDomain_ErrorStatus_ReportsWebExceptionWithoutToken(string status)
    {
        _server.RespondWithStatus("/update", status, "OK");
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        string message = Assert.Single(messages);
        Assert.StartsWith("WebException: ", message);
        Assert.DoesNotContain(TestTokens.Plain, message);
    }

    [Fact]
    public void SingleDomain_Redirect_IsFollowed()
    {
        _server.Redirect("/update", "/moved");
        _server.Respond("/moved", "OK");
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        Assert.Equal(2, _server.Requests.Count);
        RecordedRequest redirectedRequest = _server.Requests[1];
        Assert.Equal("/moved", redirectedRequest.RawUrl);
    }

    [Fact]
    public void SingleDomain_NullServiceUrl_ReportsNullReferenceException()
    {
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = null,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        string message = Assert.Single(messages);
        Assert.StartsWith("NullReferenceException: ", message);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public void SingleDomain_EmptyServiceUrl_ReportsArgumentException()
    {
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = string.Empty,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        string message = Assert.Single(messages);
        Assert.StartsWith("ArgumentException: ", message);
        Assert.Empty(_server.Requests);
    }

    /// <summary>
    /// A template without placeholders is sent as it is, without the domain and the token.
    /// </summary>
    [Fact]
    public void Template_WithoutPlaceholders_IsSentAsIs()
    {
        _server.Respond("/update", "OK");
        string template = _server.BaseUrl + "update";
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = template,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal("/update", request.RawUrl);
    }

    /// <summary>
    /// Placeholders are case-sensitive, and an unknown placeholder stays in the URL as text,
    /// with its angle brackets escaped by the URL parser.
    /// </summary>
    [Fact]
    public void Template_OtherCaseOrUnknownPlaceholder_IsLeftAsText()
    {
        _server.Respond("/update", "OK");
        string template = _server.BaseUrl + "update?a=<dom>&b=<IP>&c=<DOM>";
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = template,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal("/update?a=%3Cdom%3E&b=%3CIP%3E&c=mydomain", request.RawUrl);
    }

    /// <summary>
    /// A null value replaces its placeholder with nothing.
    /// </summary>
    [Fact]
    public void SingleDomain_NullDomainOrToken_LeavesParameterEmpty()
    {
        string nullDomainRawUrl = SendSingleDomainRequest(null, TestTokens.Plain);
        string nullTokenRawUrl = SendSingleDomainRequest("mydomain", null);

        Assert.Equal("/update?domains=&token=0123456789abcdef&ip=&ipv6=", nullDomainRawUrl);
        Assert.Equal("/update?domains=mydomain&token=&ip=&ipv6=", nullTokenRawUrl);
    }

    /// <summary>
    /// The domain list is used only when Domain is "*"; otherwise it is ignored.
    /// </summary>
    [Fact]
    public void SingleDomain_IgnoresDomainList()
    {
        _server.Respond("/update", "OK");
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        ddns.Domains.Add(new DDnsDomain
        {
            Domain = "other",
            ResolutionMode = DDnsResolutionMode.Fixed,
            ResolutionValue = "1.2.3.4",
        });
        var messages = new List<string>();

        ddns.Update(messages);

        Assert.Empty(messages);
        RecordedRequest request = Assert.Single(_server.Requests);
        Assert.Equal("/update?domains=mydomain&token=" + TestTokens.Plain + "&ip=&ipv6=", request.RawUrl);
    }

    /// <summary>
    /// NFR-3 in multi-domain mode: the message names the domain and does not contain the token.
    /// </summary>
    [Fact]
    public void MultiDomain_ServerUnreachable_ReportsExceptionWithoutToken()
    {
        int freePort = FakeHttpServer.GetFreePort();
        string template = "http://127.0.0.1:" + freePort + "/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>";
        var ddns = new DDns
        {
            Domain = "*",
            Token = TestTokens.Plain,
            ServiceURL = template,
        };
        ddns.Domains.Add(new DDnsDomain
        {
            Domain = "first",
            ResolutionMode = DDnsResolutionMode.Server,
        });
        var messages = new List<string>();

        ddns.Update(messages);

        string message = Assert.Single(messages);
        Assert.StartsWith("first: WebException: ", message);
        Assert.DoesNotContain(TestTokens.Plain, message);
    }

    /// <summary>
    /// A second update on the same object sends a second request.
    /// </summary>
    [Fact]
    public void Update_Twice_SendsTwoRequests()
    {
        _server.Respond("/update", "OK");
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        var messages = new List<string>();

        ddns.Update(messages);
        ddns.Update(messages);

        Assert.Empty(messages);
        Assert.Equal(2, _server.Requests.Count);
    }

    #endregion Test Methods

    #region Helper Methods

    public void Dispose()
    {
        _server.Dispose();
    }

    /// <summary>
    /// Sends one single-domain update and returns the path and query the server received.
    /// </summary>
    private string SendSingleDomainRequest(string domain, string token)
    {
        _server.Respond("/update", "OK");
        var ddns = new DDns
        {
            Domain = domain,
            Token = token,
            ServiceURL = _server.UpdateUrlTemplate,
        };
        var messages = new List<string>();

        ddns.Update(messages);

        RecordedRequest request = _server.Requests.Last();
        return request.RawUrl;
    }

    #endregion Helper Methods
}