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
}