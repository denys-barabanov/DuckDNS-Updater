namespace DuckDNS.Characterization.Tests.Infrastructure;

/// <summary>
/// A made-up token. It is not a real Duck DNS token and must never be replaced by one.
/// </summary>
internal static class TestTokens
{
    public const string Plain = "0123456789abcdef";

    /// <summary>
    /// <see cref="Plain"/> after the character substitution DuckDNS.cfg uses
    /// (abcdef0123456789 to f9031ace7d86524b).
    /// </summary>
    public const string Scrambled = "ce7d86524bf9031a";
}