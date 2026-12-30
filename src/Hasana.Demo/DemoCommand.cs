using Hasana.Demo.Stores;
using Hasana.Server;

namespace Hasana.Demo;

/// <summary>The commands that ask a running demo site to back up, restore or reset its data.</summary>
internal sealed class DemoCommand(DemoSettings settings, TextWriter output)
{
    private const string USAGE = "Give backup, restore <backup>, reset, " + MigrateCommand.NAME + " or " + AdminLinkCommand.NAME + ", or only options for the server to run the site.";

    /// <summary>Does the command in <paramref name="args" /> and returns the process exit code; null when they are for the server.</summary>
    public async Task<int?> RunAsync(string[] args)
    {
        if (IsForServer(args))
            return null;

        bool isKnown = DemoAction.TryReadKind(args[0], out DemoActionKind kind);
        if (!isKnown || !(args is [_] || (kind == DemoActionKind.Restore && args is [_, _])))
        {
            await output.WriteLineAsync($"There is no command \"{string.Join(' ', args)}\". {USAGE}");
            return ExitCodes.FAILURE;
        }

        DemoAction action = new(kind, args.ElementAtOrDefault(1) ?? string.Empty);
        if (kind == DemoActionKind.Restore)
        {
            IReadOnlyList<string> backups = await new DemoDatabases(settings).ListAsync(DemoKeeper.BACKUP_PREFIX, CancellationToken.None);
            if (!backups.Contains(action.Name))
            {
                string wrong = action.Name.Length == 0 ? "Name the backup to restore." : $"There is no backup \"{action.Name}\".";
                string known = backups.Count == 0 ? "There are no backups yet." : $"The backups are: {string.Join(", ", backups)}.";
                await output.WriteLineAsync($"{wrong} {known}");
                return ExitCodes.FAILURE;
            }
        }

        await new DemoRequests(settings).AskAsync(action, CancellationToken.None);
        await output.WriteLineAsync($"Asked for {kind}. The site restarts to do it; follow its log.");
        return ExitCodes.SUCCESS;
    }

    /// <summary>Whether <paramref name="args" /> are empty, start with an option or name a command of the server.</summary>
    private static bool IsForServer(string[] args) =>
        args is [] or [MigrateCommand.NAME or AdminLinkCommand.NAME, ..] or [['-' or '/', ..], ..] || args[0].Contains('=');
}
