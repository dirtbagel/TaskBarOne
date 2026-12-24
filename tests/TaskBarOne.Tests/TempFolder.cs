namespace TaskBarOne.Tests;

/// <summary>A folder of its own for one test, removed afterwards.</summary>
public abstract class TempFolder : IDisposable
{
    protected string Folder { get; } = Directory.CreateTempSubdirectory("TaskBarOne.Tests").FullName;

    protected string PathOf(string name) => Path.Combine(Folder, name);

    public void Dispose() => Directory.Delete(Folder, recursive: true);
}
