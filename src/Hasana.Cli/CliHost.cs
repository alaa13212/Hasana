namespace Hasana.Cli;

/// <summary>What the CLI uses of the computer it runs on.</summary>
internal sealed class CliHost
{
    /// <summary>The environment variable that names another folder for the sign-in.</summary>
    public const string DIRECTORY_VARIABLE = "HASANA_CONFIG_DIR";

    /// <summary>The width of a line where there is no terminal to say it.</summary>
    public const int DEFAULT_WIDTH = 100;

    /// <summary>Where answers go.</summary>
    public required TextWriter Output { get; init; }

    /// <summary>Where everything but answers goes.</summary>
    public required TextWriter Errors { get; init; }

    public required TextReader Input { get; init; }

    /// <summary>How many characters fit on a line of <see cref="Output" />.</summary>
    public int Width { get; init; } = DEFAULT_WIDTH;

    /// <summary>The folder that keeps the sign-in.</summary>
    public required string Directory { get; init; }

    public required Func<HttpMessageHandler> NewHandler { get; init; }

    /// <summary>Opens an address in the person's browser.</summary>
    public required Action<string> OpenBrowser { get; init; }

    public required TimeProvider Clock { get; init; }
}
