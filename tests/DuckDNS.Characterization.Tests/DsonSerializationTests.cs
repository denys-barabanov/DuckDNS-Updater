using Xunit;

namespace DuckDNS.Characterization.Tests;

public class DsonSerializationTests
{
    [Fact]
    public void Serialize_DefaultSettings_WritesPropertiesInDeclarationOrder()
    {
        var ddns = new DDns();

        string[] lines = DSON.Serialize(ddns);

        Assert.Equal(
            new[]
            {
                "Domain:",
                "Token:",
                "Interval:",
                "ServiceURL:https://www.duckdns.org/update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>",
            },
            lines);
    }
}
