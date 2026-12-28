namespace Hasana.Cli;

/// <summary>Why a command stopped, in words for the person.</summary>
internal sealed class CliException(string message, int exitCode = CliException.FAILED) : Exception(message)
{
    /// <summary>The exit code of a command that Hasana refused or that could not be done.</summary>
    public const int FAILED = 1;

    /// <summary>The exit code of a command written wrong.</summary>
    public const int MISUSED = 2;

    public int ExitCode { get; } = exitCode;
}
