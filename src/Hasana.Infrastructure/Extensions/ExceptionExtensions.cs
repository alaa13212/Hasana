namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for exceptions.</summary>
internal static class ExceptionExtensions
{
    /// <summary>The type and message of <paramref name="exception" /> and of each cause under it, on one line, each as <see cref="TextExtensions.AsLogText" /> leaves it; empty for none.</summary>
    public static string AsLogText(this Exception? exception)
    {
        List<string> causes = new();
        for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
            causes.Add($"{cause.GetType().Name}: {cause.Message}".AsLogText());

        return string.Join(" <- ", causes);
    }
}
