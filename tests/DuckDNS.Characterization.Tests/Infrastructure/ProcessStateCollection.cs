using Xunit;

namespace DuckDNS.Characterization.Tests.Infrastructure;

/// <summary>
/// Tests that change process-wide state, such as the current directory,
/// run in this collection, one at a time and never alongside other tests.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessStateCollection
{
    public const string Name = "Process state";
}