using DuckDNS.Characterization.Tests.Infrastructure;
using System;
using System.IO;
using System.Linq;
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
        var ddns = new DDns
        {
            Domain = "*",
            Token = TestTokens.Plain,
            Interval = "5m",
        };
        ddns.Domains.Add(new DDnsDomain
        {
            Domain = "first",
            ResolutionMode = DDnsResolutionMode.Server,
        });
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

    /// <summary>
    /// The file is UTF-8 without a byte order mark, and every line, the last one included, ends with CRLF.
    /// </summary>
    [Fact]
    public void Save_WritesUtf8WithoutBomAndCrlf()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            Interval = "5m",
        };

        bool saved = ddns.Save();

        Assert.True(saved);
        byte[] bytes = File.ReadAllBytes(_dir.ConfigPath);
        Assert.NotEqual(0xEF, bytes[0]);
        byte[] lastBytes = bytes.Skip(bytes.Length - 2).ToArray();
        Assert.Equal(new byte[] { 13, 10 }, lastBytes);
        string text = File.ReadAllText(_dir.ConfigPath);
        string[] lines = text.Split(["\r\n"], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);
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
    /// D-6: the substitution covers only lowercase a-f and digits, so uppercase letters of a token
    /// are written as they are, and the token still comes back unchanged.
    /// </summary>
    [Fact]
    public void SaveThenLoad_UppercaseToken_KeepsUppercaseLettersUnscrambled()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        var saving = new DDns
        {
            Domain = "mydomain",
            Token = "ABCdef0123",
            Interval = "5m",
        };
        Assert.True(saving.Save());

        string[] savedLines = File.ReadAllLines(_dir.ConfigPath);
        var loading = new DDns();
        loading.Load();

        Assert.Contains("Token:ABC31ace7d", savedLines);
        Assert.Equal("ABCdef0123", loading.Token);
    }

    /// <summary>
    /// D-1: after a failed write the token stays scrambled in memory.
    /// </summary>
    [Fact]
    public void Save_WhenWriteFails_ReturnsFalseAndLeavesTokenScrambled()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        File.SetAttributes(_dir.ConfigPath, FileAttributes.ReadOnly);
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            Interval = "5m",
        };

        bool saved = ddns.Save();

        Assert.False(saved);
        Assert.Equal(TestTokens.Scrambled, ddns.Token);
    }

    /// <summary>
    /// Without DuckDNS.cfg in the current directory the file goes next to DuckDNS.exe.
    /// </summary>
    [Fact]
    public void Save_WithoutFileInCurrentDirectory_WritesNextToExecutable()
    {
        string exeDirectory = Path.GetDirectoryName(typeof(DDns).Assembly.Location);
        string exeConfigPath = Path.Combine(exeDirectory, "DuckDNS.cfg");
        Assert.False(File.Exists(exeConfigPath), "A DuckDNS.cfg next to the executable would be overwritten: " + exeConfigPath);
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            Interval = "5m",
        };

        try
        {
            bool saved = ddns.Save();

            Assert.True(saved);
            Assert.True(File.Exists(exeConfigPath));
            Assert.False(File.Exists(_dir.ConfigPath));
        }
        finally
        {
            File.Delete(exeConfigPath);
        }
    }

    /// <summary>
    /// An unset value is written as an empty one and comes back as an empty string, not null.
    /// </summary>
    [Fact]
    public void SaveThenLoad_NullValues_ComeBackEmpty()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        var saving = new DDns { Domain = "*", Token = TestTokens.Plain };
        saving.Domains.Add(new DDnsDomain
        {
            Domain = "first",
            ResolutionMode = DDnsResolutionMode.Server,
        });
        Assert.True(saving.Save());

        var loading = new DDns();
        loading.Load();

        Assert.Equal(string.Empty, loading.Interval);
        DDnsDomain domain = Assert.Single(loading.Domains);
        Assert.Equal(string.Empty, domain.ResolutionValue);
        Assert.Equal(string.Empty, domain.BindIP);
    }

    /// <summary>
    /// A line break inside a value is written as is and splits the line, so the next load fails.
    /// </summary>
    [Fact]
    public void SaveThenLoad_LineBreakInValue_BreaksTheFile()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        var saving = new DDns
        {
            Domain = "my\ndomain",
            Token = TestTokens.Plain,
            Interval = "5m",
        };

        bool saved = saving.Save();

        Assert.True(saved);
        var loading = new DDns();
        Exception e = Assert.Throws<Exception>(() => loading.Load());
        Assert.Equal("Line error: domain", e.Message);
    }

    /// <summary>
    /// Saving over a longer file replaces it completely; nothing of the old content is left.
    /// </summary>
    [Fact]
    public void Save_OverLongerFile_LeavesNoOldContent()
    {
        File.WriteAllLines(_dir.ConfigPath, V2File);
        var ddns = new DDns
        {
            Domain = "mydomain",
            Token = TestTokens.Plain,
            Interval = "5m",
        };

        bool saved = ddns.Save();

        Assert.True(saved);
        AssertSavedContent(
        [
            "Domain:mydomain",
            "Token:" + TestTokens.Scrambled,
            "Interval:5m",
            "ServiceURL:https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>",
        ]);
    }

    /// <summary>
    /// A null domain in the list is written as a ":null" item.
    /// </summary>
    [Fact]
    public void Save_NullDomainInList_WritesNullItem()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);
        var ddns = new DDns
        {
            Domain = "*",
            Token = TestTokens.Plain,
            Interval = "5m",
        };
        ddns.Domains.Add(null);

        bool saved = ddns.Save();

        Assert.True(saved);
        AssertSavedContent(
        [
            "Domain:*",
            "Token:" + TestTokens.Scrambled,
            "Interval:5m",
            "ServiceURL:https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>",
            "Domains[",
            ":null",
            "]",
        ]);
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