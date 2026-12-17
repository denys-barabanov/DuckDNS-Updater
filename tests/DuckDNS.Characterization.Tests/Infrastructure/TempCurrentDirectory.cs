using System;
using System.IO;

namespace DuckDNS.Characterization.Tests.Infrastructure;

/// <summary>
/// Creates an empty temporary directory and makes it the current directory,
/// because <see cref="DDns"/> looks for DuckDNS.cfg in the current directory first.
/// Restores the previous current directory and deletes the temporary one on dispose.
/// Directories left behind by earlier runs that never reached dispose are deleted
/// once per process, when the class is first used.
/// </summary>
internal sealed class TempCurrentDirectory : IDisposable
{
    #region Fields

    private const string NamePrefix = "DuckDNS.Tests.";

    // A directory older than this was left by a run that ended without Dispose
    // (a killed or hung test process); a live test keeps its directory for seconds.
    private static readonly TimeSpan LeftoverAge = TimeSpan.FromHours(1);

    private readonly string _previous;

    #endregion Fields

    #region Constructors

    static TempCurrentDirectory()
    {
        DeleteLeftovers();
    }

    public TempCurrentDirectory()
    {
        string name = NamePrefix + Guid.NewGuid().ToString("N");
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), name);
        Directory.CreateDirectory(Path);
        _previous = Environment.CurrentDirectory;
        Environment.CurrentDirectory = Path;
    }

    #endregion Constructors

    #region Properties

    public string Path { get; }

    public string ConfigPath => System.IO.Path.Combine(Path, "DuckDNS.cfg");

    #endregion Properties

    #region Methods

    public void Dispose()
    {
        Environment.CurrentDirectory = _previous;
        Delete(Path);
    }

    private static void DeleteLeftovers()
    {
        string tempPath = System.IO.Path.GetTempPath();
        DateTime cutoff = DateTime.UtcNow - LeftoverAge;
        foreach (string directory in Directory.GetDirectories(tempPath, NamePrefix + "*"))
        {
            if (Directory.GetCreationTimeUtc(directory) >= cutoff)
                continue;
            try
            {
                Delete(directory);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Something still holds the directory; a later run tries again.
            }
        }
    }

    private static void Delete(string directory)
    {
        foreach (string file in Directory.GetFiles(directory))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(directory, recursive: true);
    }

    #endregion Methods
}