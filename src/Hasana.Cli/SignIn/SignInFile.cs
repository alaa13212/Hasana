using System.Text.Json;

namespace Hasana.Cli.SignIn;

/// <summary>The file that keeps the sign-in, which only the person's own account may read.</summary>
internal sealed class SignInFile(CliHost host)
{
    private const UnixFileMode OWNER_ONLY = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>How long a command waits for another to finish with the sign-in.</summary>
    private static readonly TimeSpan HOLD_LIMIT = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan HOLD_RETRY = TimeSpan.FromMilliseconds(50);

    private string FilePath => Path.Combine(host.Directory, "sign-in.json");

    /// <summary>The sign-in; null when there is none.</summary>
    public SavedSignIn? Read()
    {
        try
        {
            return JsonSerializer.Deserialize<SavedSignIn>(File.ReadAllText(FilePath));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Replaces the sign-in in one step.</summary>
    public void Write(SavedSignIn signIn)
    {
        string draft = FilePath + ".new";
        File.Delete(draft);
        using (StreamWriter writer = new(new FileStream(draft, Options(FileMode.CreateNew))))
            writer.Write(JsonSerializer.Serialize(signIn));

        File.Move(draft, FilePath, overwrite: true);
    }

    public void Delete() => File.Delete(FilePath);

    /// <summary>Keeps other commands from changing the sign-in until the answer is disposed.</summary>
    public async Task<IDisposable> HoldAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(host.Directory);
        long started = host.Clock.GetTimestamp();
        while (true)
        {
            try
            {
                return new FileStream(Path.Combine(host.Directory, "sign-in.lock"), Options(FileMode.OpenOrCreate));
            }
            catch (IOException) when (host.Clock.GetElapsedTime(started) < HOLD_LIMIT)
            {
                await Task.Delay(HOLD_RETRY, host.Clock, cancellationToken);
            }
        }
    }

    private static FileStreamOptions Options(FileMode mode)
    {
        FileStreamOptions options = new() { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = OWNER_ONLY;

        return options;
    }
}
