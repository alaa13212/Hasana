namespace Hasana.Server.Apis.Tests;

/// <summary>The server's entry point, run as <c>docker run hasana &lt;args&gt;</c> would run it.</summary>
internal static class HasanaImage
{
    /// <summary>Runs the image with <paramref name="args" /> against <paramref name="database" /> and returns its exit code.</summary>
    public static Task<int> RunAsync(string database, params string[] args)
    {
        string[] withDatabase = [.. args, $"--ConnectionStrings:Hasana={database}"];
        return Task.Run(() => (int)typeof(Program).Assembly.EntryPoint!.Invoke(null, [withDatabase])!);
    }
}
