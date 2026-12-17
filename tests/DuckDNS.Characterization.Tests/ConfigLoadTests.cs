using DuckDNS.Characterization.Tests.Infrastructure;
using System;
using System.IO;
using System.Text;
using Xunit;

namespace DuckDNS.Characterization.Tests;

[Collection(ProcessStateCollection.Name)]
public sealed class ConfigLoadTests : IDisposable
{
    #region Fields

    private const string DefaultServiceUrl = "https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>";

    /// <summary>
    /// A valid v2 file with one empty line: inside a domain block, between top-level properties, at the end.
    /// </summary>
    public static readonly TheoryData<string[]> V2FilesWithEmptyLine = new()
    {
        new[] { "Domain:*", "Interval:5m", "Domains[", "\tDomain:first", string.Empty, "\tResolutionMode:Server", "]" },
        new[] { "Domain:*", string.Empty, "Interval:5m", "Domains[", "\tDomain:first", "\tResolutionMode:Server", "]" },
        new[] { "Domain:*", "Interval:5m", "Domains[", "\tDomain:first", "\tResolutionMode:Server", "]", string.Empty },
    };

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

    /// <summary>
    /// Only the two exact flags switch to multi-domain mode; the comparison is case-sensitive
    /// and any other fourth line is ignored.
    /// </summary>
    [Theory]
    [InlineData("test")]
    [InlineData("")]
    [InlineData("ownresolveips")]
    [InlineData("OwnResolveIPs ")]
    [InlineData(" OwnResolveIPs")]
    public void Load_V1_WithOtherFourthLine_StaysSingleDomain(string flag)
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain", TestTokens.Scrambled, "10m", flag]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Equal(TestTokens.Plain, ddns.Token);
        Assert.Equal("10m", ddns.Interval);
        Assert.Empty(ddns.Domains);
    }

    /// <summary>
    /// v1 is read by line number, so a domain broken over two lines shifts every later value
    /// without an error: the second half becomes the token and the token becomes the interval.
    /// </summary>
    [Fact]
    public void Load_V1_DomainBrokenOverTwoLines_ShiftsValuesSilently()
    {
        File.WriteAllLines(_dir.ConfigPath, ["my", "domain", TestTokens.Scrambled, "10m"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("my", ddns.Domain);
        Assert.Equal("3omfin", ddns.Token);
        Assert.Equal(TestTokens.Scrambled, ddns.Interval);
        Assert.Empty(ddns.Domains);
    }

    /// <summary>
    /// Empty lines are not skipped: an empty line in the middle of a v1 file is a value of its own
    /// and shifts every later value, like any other extra line.
    /// </summary>
    [Fact]
    public void Load_V1_EmptyLineInTheMiddle_ShiftsValuesSilently()
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain", string.Empty, TestTokens.Scrambled, "10m"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Equal(string.Empty, ddns.Token);
        Assert.Equal(TestTokens.Scrambled, ddns.Interval);
        Assert.Empty(ddns.Domains);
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

    /// <summary>
    /// The application writes CRLF, but a file edited by hand with LF line endings is read the same way.
    /// </summary>
    [Fact]
    public void Load_V2_WithLfLineEndings_ReadsAllProperties()
    {
        string[] lines =
        [
            "Domain:*",
            "Token:" + TestTokens.Scrambled,
            "Interval:5m",
            "Domains[",
            "\tDomain:first",
            "\tResolutionMode:Fixed",
            "\tResolutionValue:1.2.3.4",
            "\tBindIP:",
            "]",
        ];
        string content = string.Join("\n", lines) + "\n";
        File.WriteAllText(_dir.ConfigPath, content);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("*", ddns.Domain);
        Assert.Equal(TestTokens.Plain, ddns.Token);
        Assert.Equal("5m", ddns.Interval);
        DDnsDomain domain = Assert.Single(ddns.Domains);
        Assert.Equal("first", domain.Domain);
        Assert.Equal(DDnsResolutionMode.Fixed, domain.ResolutionMode);
        Assert.Equal("1.2.3.4", domain.ResolutionValue);
        Assert.Equal(string.Empty, domain.BindIP);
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

    /// <summary>
    /// Unlike v1, v2 does not accept empty lines anywhere: an empty line is a malformed line,
    /// so a blank line added at the end by a text editor stops the application at startup.
    /// </summary>
    [Theory]
    [MemberData(nameof(V2FilesWithEmptyLine))]
    public void Load_V2_EmptyLine_Throws(string[] lines)
    {
        File.WriteAllLines(_dir.ConfigPath, lines);

        var ddns = new DDns();

        Exception e = Assert.Throws<Exception>(() => ddns.Load());
        Assert.Equal("Line error: ", e.Message);
    }

    /// <summary>
    /// An enum value is parsed with Enum.Parse: unknown names, another case and empty values throw.
    /// </summary>
    [Theory]
    [InlineData("Bogus")]
    [InlineData("fixed")]
    [InlineData("")]
    public void Load_V2_InvalidResolutionMode_Throws(string value)
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:*", "Domains[", "\tDomain:first", "\tResolutionMode:" + value, "]"]);

        var ddns = new DDns();

        Assert.Throws<ArgumentException>(() => ddns.Load());
    }

    /// <summary>
    /// Enum.Parse accepts any number, even one the enum does not define.
    /// </summary>
    [Fact]
    public void Load_V2_NumericResolutionMode_IsAcceptedEvenIfUndefined()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:*", "Domains[", "\tDomain:first", "\tResolutionMode:99", "]"]);

        var ddns = new DDns();
        ddns.Load();

        DDnsDomain domain = Assert.Single(ddns.Domains);
        Assert.Equal((DDnsResolutionMode)99, domain.ResolutionMode);
    }

    [Fact]
    public void Load_V2_StrayClosingBracket_StopsReading()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:mydomain", "]", "Interval:1h"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Null(ddns.Interval);
    }

    /// <summary>
    /// Only the header of an unknown list is skipped: the lines inside the block are applied
    /// to the top-level object, and its closing bracket then stops reading.
    /// </summary>
    [Fact]
    public void Load_V2_UnknownList_LeaksItsLinesToTopLevelAndStopsReading()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:mydomain", "Unknown[", "\tDomain:leaked", "]", "Interval:1h"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("leaked", ddns.Domain);
        Assert.Null(ddns.Interval);
    }

    [Fact]
    public void Load_V2_ListHeaderOnScalarProperty_Throws()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Interval:1h", "Domain[", "\tDomain:first", "]"]);

        var ddns = new DDns();

        Exception e = Assert.Throws<Exception>(() => ddns.Load());
        Assert.Equal("Unsupported list type", e.Message);
    }

    [Fact]
    public void Load_V2_UnclosedListItem_IsReadToTheEnd()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:*", "Domains[", "\tDomain:first", "\tResolutionMode:Fixed"]);

        var ddns = new DDns();
        ddns.Load();

        DDnsDomain domain = Assert.Single(ddns.Domains);
        Assert.Equal("first", domain.Domain);
        Assert.Equal(DDnsResolutionMode.Fixed, domain.ResolutionMode);
    }

    /// <summary>
    /// The version is decided by the first line alone: without a colon the file is read as v1,
    /// even if the rest is v2.
    /// </summary>
    [Fact]
    public void Load_FirstLineWithoutColon_IsReadAsV1()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domains[", "\tDomain:first", "\tResolutionMode:Fixed", "]", "Domain:*"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("Domains[", ddns.Domain);
        Assert.Equal("\tResolutionMode:Fixed", ddns.Interval);
        Assert.Empty(ddns.Domains);
    }

    /// <summary>
    /// An empty file has no first line with a colon, so it is read as v1 with empty values
    /// and the default interval, unlike a missing file, which leaves the properties null.
    /// </summary>
    [Fact]
    public void Load_EmptyFile_IsReadAsV1WithEmptyValues()
    {
        File.WriteAllText(_dir.ConfigPath, string.Empty);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal(string.Empty, ddns.Domain);
        Assert.Equal(string.Empty, ddns.Token);
        Assert.Equal("30m", ddns.Interval);
        Assert.Empty(ddns.Domains);
    }

    [Fact]
    public void Load_V1_SingleLine_ReadsDomainOnly()
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Equal(string.Empty, ddns.Token);
        Assert.Equal("30m", ddns.Interval);
    }

    /// <summary>
    /// The token is always passed through the character substitution after a v2 file is read,
    /// so a missing token becomes an empty string, while other missing properties keep their
    /// initial values (null, or the default URL for ServiceURL).
    /// </summary>
    [Fact]
    public void Load_V2_WithoutToken_GivesEmptyToken()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:mydomain"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal(string.Empty, ddns.Token);
        Assert.Null(ddns.Interval);
    }

    /// <summary>
    /// Names are trimmed, values are not: a space after the colon becomes part of the value.
    /// </summary>
    [Fact]
    public void Load_V2_TrimsNamesButNotValues()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain: mydomain", " Interval :5m"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal(" mydomain", ddns.Domain);
        Assert.Equal("5m", ddns.Interval);
    }

    /// <summary>
    /// A name in another case is an unknown property and is ignored silently.
    /// </summary>
    [Fact]
    public void Load_V2_PropertyNamesAreCaseSensitive()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:mydomain", "interval:5m"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Null(ddns.Interval);
    }

    /// <summary>
    /// A byte order mark, as some editors write it, is skipped and the first property is read.
    /// </summary>
    [Fact]
    public void Load_V2_WithUtf8Bom_ReadsFirstProperty()
    {
        File.WriteAllText(_dir.ConfigPath, "Domain:mydomain\r\nInterval:5m\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("mydomain", ddns.Domain);
        Assert.Equal("5m", ddns.Interval);
    }

    [Fact]
    public void Load_V2_RepeatedProperty_LastValueWins()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:first", "Interval:5m", "Domain:second"]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal("second", ddns.Domain);
    }

    [Fact]
    public void Load_V2_RepeatedDomainBlock_AddsAnotherDomain()
    {
        string[] block = ["Domains[", "\tDomain:same", "\tResolutionMode:Server", "]"];
        File.WriteAllLines(_dir.ConfigPath, ["Domain:*", .. block, .. block]);

        var ddns = new DDns();
        ddns.Load();

        Assert.Equal(2, ddns.Domains.Count);
        Assert.All(ddns.Domains, d => Assert.Equal("same", d.Domain));
    }

    /// <summary>
    /// A ":null" list item becomes a null domain. It leaves the closing bracket unread,
    /// so that bracket then ends the reading of the file.
    /// </summary>
    [Fact]
    public void Load_V2_NullListItem_AddsNullDomainAndStopsReading()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:*", "Domains[", ":null", "]", "Interval:5m"]);

        var ddns = new DDns();
        ddns.Load();

        DDnsDomain domain = Assert.Single(ddns.Domains);
        Assert.Null(domain);
        Assert.Null(ddns.Interval);
    }

    /// <summary>
    /// A second Load on the same object adds the v2 domains again: the list is not cleared.
    /// The application calls Load only once, from the main form's constructor.
    /// </summary>
    [Fact]
    public void Load_V2_Twice_DuplicatesDomains()
    {
        File.WriteAllLines(_dir.ConfigPath, ["Domain:*", "Domains[", "\tDomain:first", "\tResolutionMode:Server", "]"]);
        var ddns = new DDns();

        ddns.Load();
        ddns.Load();

        Assert.Equal(2, ddns.Domains.Count);
    }

    /// <summary>
    /// A second Load of a v1 file does not duplicate: v1 clears the list first.
    /// </summary>
    [Fact]
    public void Load_V1_Twice_KeepsOneDomain()
    {
        File.WriteAllLines(_dir.ConfigPath, ["mydomain", TestTokens.Scrambled, "10m", "OwnResolveIPs"]);
        var ddns = new DDns();

        ddns.Load();
        ddns.Load();

        Assert.Single(ddns.Domains);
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