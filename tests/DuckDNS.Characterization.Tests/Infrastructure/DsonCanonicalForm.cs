using System;
using System.Collections.Generic;
using System.Linq;

namespace DuckDNS.Characterization.Tests.Infrastructure;

/// <summary>
/// Turns DuckDNS.cfg (v2, "DSON") lines into a form that ignores the order of properties
/// and of the lines inside each list item, but keeps the order of the list items themselves.
/// </summary>
/// <remarks>
/// DSON writes properties in the order <c>Type.GetProperties()</c> returns them. On .NET Framework
/// that order is not stable within a process: it depends on earlier reflection calls, for example
/// <c>GetProperty(name)</c> made while reading a file. The tests observed both
/// "Domain, Token, Interval" and "Domain, Interval, Token" for the same object. Readers find
/// properties by name, so the order does not change what a file means; the tests therefore
/// compare content, not order.
/// </remarks>
internal static class DsonCanonicalForm
{
    public static string Of(IEnumerable<string> lines)
    {
        var properties = new List<string>();
        var items = new List<string>();
        using IEnumerator<string> e = lines.GetEnumerator();
        while (e.MoveNext())
        {
            string line = e.Current;
            if (line.EndsWith("[", StringComparison.Ordinal) && line.IndexOf(':') < 0)
            {
                var itemLines = new List<string>();
                while (e.MoveNext() && e.Current != "]")
                    itemLines.Add(e.Current);
                itemLines.Sort(StringComparer.Ordinal);
                string item = line + "\n" + string.Join("\n", itemLines) + "\n]";
                items.Add(item);
            }
            else
            {
                properties.Add(line);
            }
        }
        properties.Sort(StringComparer.Ordinal);
        string canonical = string.Join("\n", properties.Concat(items));
        return canonical;
    }
}