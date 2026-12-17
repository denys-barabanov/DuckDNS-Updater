using DuckDNS.Characterization.Tests.Infrastructure;
using System;
using System.IO;
using Xunit;

namespace DuckDNS.Characterization.Tests;

[Collection(ProcessStateCollection.Name)]
public sealed class ConfigLoadTests : IDisposable
{
    #region Fields

    private const string DefaultServiceUrl = "https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>";

    private readonly TempCurrentDirectory _dir = new();

    #endregion Fields

    #region Test Methods

    [Fact]
    public void Load_V1_ReadsDomainTokenAndInterval()
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain", TestTokens.Scrambled, "10m"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Equal(TestTokens.Plain, ddns.Token);
        Assert.Equal("10m", ddns.Interval);
        Assert.Equal(DefaultServiceUrl, ddns.ServiceURL);
        Assert.Empty(ddns.Domains);
    }

    [Fact]
    public void Load_V1_WithoutInterval_DefaultsTo30m()
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain", TestTokens.Scrambled]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("30m", ddns.Interval);
    }

    [Theory]
    [InlineData("OwnResolveIPs")]
    [InlineData("OwnResolveIpv6")]
    public void Load_V1_WithOwnResolve_BecomesMultiDomainWithLocalMode(string flag)
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain", TestTokens.Scrambled, "10m", flag]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("*", ddns.Domain);
        DDnsDomain domain = Assert.Single(ddns.Domains);
        Assert.Equal("mydomain", domain.Domain);
        Assert.Equal(DDnsResolutionMode.Local, domain.ResolutionMode);
        Assert.Null(domain.ResolutionValue);
        Assert.Null(domain.BindIP);
    }

    [Fact]
    public void Load_V2_ReadsAllProperties()
    {
        File.WriteAllLines(_dir.ConfigPath,
        [
            "Domain:*",
            "Token:" + TestTokens.Scrambled,
            "Interval:5m",
            "ServiceURL:http://example.invalid/u?d=<DOM>&t=<TKN>",
            "Domains[",
            "\tDomain:first",
            "\tResolutionMode:Fixed",
            "\tResolutionValue:1.2.3.4",
            "\tBindIP:",
            "]",
            "Domains[",
            "\tDomain:second",
            "\tResolutionMode:WebService",
            "\tResolutionValue:http://example.invalid/ip",
            "\tBindIP:192.168.1.10",
            "]",
        ]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("*", ddns.Domain);
        Assert.Equal(TestTokens.Plain, ddns.Token);
        Assert.Equal("5m", ddns.Interval);
        Assert.Equal("http://example.invalid/u?d=<DOM>&t=<TKN>", ddns.ServiceURL);
        Assert.Collection(ddns.Domains,
            d =>
            {
                Assert.Equal("first", d.Domain);
                Assert.Equal(DDnsResolutionMode.Fixed, d.ResolutionMode);
                Assert.Equal("1.2.3.4", d.ResolutionValue);
                Assert.Equal(string.Empty, d.BindIP);
            },
            d =>
            {
                Assert.Equal("second", d.Domain);
                Assert.Equal(DDnsResolutionMode.WebService, d.ResolutionMode);
                Assert.Equal("http://example.invalid/ip", d.ResolutionValue);
                Assert.Equal("192.168.1.10", d.BindIP);
            });
    }

    [Fact]
    public void Load_V2_IgnoresUnknownProperties()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:mydomain", "Unknown:value", "Interval:1h"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Equal("1h", ddns.Interval);
    }

    [Fact]
    public void Load_V2_MalformedLine_Throws()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:mydomain", "garbage"]);

        var ddns = new DDns();

        Exception e = Assert.Throws<Exception>(() => ddns.Load());
        Assert.Equal("Line error: garbage", e.Message);
    }

    [Fact]
    public void Load_NoFile_LeavesPropertiesUnset()
    {
        var ddns = new DDns();
        ddns.Load();

        Assert.Null(ddns.Domain);
        Assert.Null(ddns.Token);
        Assert.Null(ddns.Interval);
        Assert.Equal(DefaultServiceUrl, ddns.ServiceURL);
        Assert.Empty(ddns.Domains);
    }

    /// <summary>
    /// D-7: read errors are ignored silently.
    /// </summary>
    [Fact]
    public void Load_UnreadableFile_IsIgnoredSilently()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:mydomain"]);
        using var _ = new FileStream(_dir.ConfigPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var ddns = new DDns();
        ddns.Load();

        Assert.Null(ddns.Domain);
    }

    #endregion Test Methods

    #region Helper Methods

    public void Dispose()
    {
        _dir.Dispose();
    }

    #endregion Helper Methods
}