using DuckDNS.Characterization.Tests.Infrastructure;
using Xunit;

namespace DuckDNS.Characterization.Tests;

public class DsonSerializationTests
{
    [Fact]
    public void Serialize_DefaultSettings_WritesScalarPropertiesAndNoEmptyList()
    {
        var ddns = new DDns();

        string[] lines = DSON.Serialize(ddns);

        string expected = DsonCanonicalForm.Of(
        [
            "Domain:",
            "Token:",
            "Interval:",
            "ServiceURL:https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>",
        ]);
        string actual = DsonCanonicalForm.Of(lines);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Serialize_Domains_WritesOneTabIndentedBlockPerDomainInListOrder()
    {
        var ddns = new DDns { Domain = "*" };
        ddns.Domains.Add(new DDnsDomain { Domain = "first", ResolutionMode = DDnsResolutionMode.Local });
        ddns.Domains.Add(new DDnsDomain { Domain = "second", ResolutionMode = DDnsResolutionMode.Fixed, ResolutionValue = "1.2.3.4" });

        string[] lines = DSON.Serialize(ddns);

        string expected = DsonCanonicalForm.Of(
        [
            "Domain:*",
            "Token:",
            "Interval:",
            "ServiceURL:https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>",
            "Domains[",
            "\tDomain:first",
            "\tResolutionMode:Local",
            "\tResolutionValue:",
            "\tBindIP:",
            "]",
            "Domains[",
            "\tDomain:second",
            "\tResolutionMode:Fixed",
            "\tResolutionValue:1.2.3.4",
            "\tBindIP:",
            "]",
        ]);
        string actual = DsonCanonicalForm.Of(lines);
        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// Values are written as they are, without escaping, and read back unchanged:
    /// reading splits a line at its first colon and does not trim the value.
    /// </summary>
    [Theory]
    [InlineData("http://localhost:8080/update?d=<DOM>")]
    [InlineData(" padded ")]
    [InlineData("\ttabbed")]
    [InlineData("]")]
    [InlineData(":null")]
    public void SerializeThenDeserialize_ValueWithSpecialCharacters_IsKeptVerbatim(string value)
    {
        var ddns = new DDns { Domain = value, Interval = "5m" };

        string[] lines = DSON.Serialize(ddns);
        var restored = new DDns();
        DSON.DeserializeInto(restored, lines);

        string expectedLine = "Domain:" + value;
        Assert.Contains(expectedLine, lines);
        Assert.Equal(value, restored.Domain);
        Assert.Equal("5m", restored.Interval);
    }

    /// <summary>
    /// An enum value the enum does not define is written as its number.
    /// </summary>
    [Fact]
    public void Serialize_UndefinedResolutionMode_WritesNumber()
    {
        var ddns = new DDns { Domain = "*" };
        ddns.Domains.Add(new DDnsDomain { Domain = "first", ResolutionMode = (DDnsResolutionMode)99 });

        string[] lines = DSON.Serialize(ddns);

        Assert.Contains("\tResolutionMode:99", lines);
    }

    /// <summary>
    /// Serializing null gives a single ":null" line. Not reachable from the application,
    /// which always passes the settings object.
    /// </summary>
    [Fact]
    public void Serialize_Null_WritesNullMarker()
    {
        string[] lines = DSON.Serialize(null);

        Assert.Equal([":null"], lines);
    }
}