using DuckDNS.Characterization.Tests.Infrastructure;
using System;
using System.IO;
using Xunit;

namespace DuckDNS.Characterization.Tests;

[Collection(ProcessStateCollection.Name)]
public sealed class ConfigSaveTests : IDisposable
{
    #region Fields

    private static readonly string[] V2File =
    [
        "Domain:*",
        "Token:" + TestTokens.Scrambled,
        "Interval:5m",
        "ServiceURL:https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>",
        "Domains[",
        "\tDomain:first",
        "\tResolutionMode:Server",
        "\tResolutionValue:",
        "\tBindIP:",
        "]",
        "Domains[",
        "\tDomain:second",
        "\tResolutionMode:Host",
        "\tResolutionValue:example.invalid",
        "\tBindIP:192.168.1.10",
        "]",
    ];

    private readonly TempCurrentDirectory _dir = new();

    #endregion Fields

    #region Test Methods

    [Fact]
    public void Save_WritesV2FormatWithScrambledToken()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        var ddns = new DDns { Domain = "*", Token = TestTokens.Plain, Interval = "5m" };
        ddns.Domains.Add(new DDnsDomain { Domain = "first", ResolutionMode = DDnsResolutionMode.Server });
        ddns.Domains.Add(new DDnsDomain
        {
            Domain = "second",
            ResolutionMode = DDnsResolutionMode.Host,
            ResolutionValue = "example.invalid",
            BindIP = "192.168.1.10",
        });

        bool saved = ddns.Save();

        Assert.True(saved);
        AssertSavedContent(V2File);
        Assert.Equal(TestTokens.Plain, ddns.Token);
    }

    [Fact]
    public void LoadThenSave_V2_KeepsContent()
    {
        File.WriteAllLines(_dir.ConfigPath, V2File);

        var ddns = new DDns();
        ddns.Load();
        bool saved = ddns.Save();

        Assert.True(saved);
        AssertSavedContent(V2File);
    }

    [Fact]
    public void LoadThenSave_V1_ConvertsToV2()
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain", TestTokens.Scrambled, "10m"]);

        var ddns = new DDns();
        ddns.Load();
        bool saved = ddns.Save();

        Assert.True(saved);
        AssertSavedContent(
        [
            "Domain:mydomain",
            "Token:" + TestTokens.Scrambled,
            "Interval:10m",
            "ServiceURL:https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>",
        ]);
    }

    /// <summary>
    /// D-1: after a failed write the token stays scrambled in memory.
    /// </summary>
    [Fact]
    public void Save_WhenWriteFails_ReturnsFalseAndLeavesTokenScrambled()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        File.SetAttributes(_dir.ConfigPath, FileAttributes.ReadOnly);
        var ddns = new DDns { Domain = "mydomain", Token = TestTokens.Plain, Interval = "5m" };

        bool saved = ddns.Save();

        Assert.False(saved);
        Assert.Equal(TestTokens.Scrambled, ddns.Token);
    }

    #endregion Test Methods

    #region Helper Methods

    public void Dispose()
    {
        _dir.Dispose();
    }

    private void AssertSavedContent(string[] expectedLines)
    {
        string expected = DsonCanonicalForm.Of(expectedLines);
        string[] savedLines = File.ReadAllLines(_dir.ConfigPath);
        string actual = DsonCanonicalForm.Of(savedLines);
        Assert.Equal(expected, actual);
    }

    #endregion Helper Methods
}