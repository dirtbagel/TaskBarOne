namespace TaskBarOne;

/// <summary>
/// Which copy this is. Started with --test, TaskBarOne keeps its settings, pins and log in a folder of its own and
/// leaves start-with-Windows and updates alone, so trying a new build never touches the everyday copy's choices.
/// </summary>
internal static class Edition
{
    public const string TestArg = "--test";

    public static readonly bool IsTest = Environment.GetCommandLineArgs().Skip(1).Contains(TestArg);

    /// <summary>The folder's name under %LOCALAPPDATA%.</summary>
    public static string DataFolderName => IsTest ? "TaskBarOne Test" : "TaskBarOne";

    /// <summary>The version in TaskBarOne.csproj, as major.minor.patch.</summary>
    public static Version Version { get; } =
        typeof(Edition).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);
}
