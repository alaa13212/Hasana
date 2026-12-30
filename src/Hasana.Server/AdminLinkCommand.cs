using Hasana.Application.SignIn;
using Hasana.Infrastructure.DependencyInjection;

namespace Hasana.Server;

/// <summary>
///     The <c>admin-link [email] [address]</c> command: prints a one-time link that signs in the workspace admin with that
///     email, or the first workspace admin, as a whole link on the Hasana address when one is given, else as a path; one line that says so when there is no such admin.
///     When no active workspace admin is left, it makes the active person with that email one and says so.
/// </summary>
internal static class AdminLinkCommand
{
    public const string NAME = "admin-link";

    /// <summary>Issues the link, writes it to the context's output and returns the process exit code.</summary>
    public static async Task<int> RunAsync(string[] args, CommandContext context)
    {
        string[] answers = args.TakeWhile(arg => !arg.StartsWith('-')).ToArray();
        Uri? address = answers.Select(AddressOf).OfType<Uri>().FirstOrDefault();
        string? email = answers.FirstOrDefault(answer => AddressOf(answer) is null);
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args[answers.Length..]);
        builder.Services.AddSingleton(context.Clock);
        builder.Services.AddInfrastructure(builder.Configuration, shouldRunJobs: false);
        using IHost host = builder.Build();
        ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AdminLinkCommand));
        try
        {
            await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
            IssuedAdminSignInLink? link = await scope.ServiceProvider.GetRequiredService<IAdminSignInLinkService>().IssueAsync(email, CancellationToken.None);
            if (link is null)
            {
                await context.Output.WriteLineAsync(email is null ? "Hasana has no active workspace admin. Give the email of an active person to make them one." : $"No active workspace admin has the email {email}.");
                return ExitCodes.FAILURE;
            }

            if (link.IsMadeAdmin)
                await context.Output.WriteLineAsync($"Hasana had no active workspace admin, so {link.Name} <{link.Email}> is now one again.");

            string opening = address is null ? "Open this path on your Hasana address" : "Open this link";
            await context.Output.WriteLineAsync($"{opening} to sign in as {link.Name} <{link.Email}>. It works once, until {link.ExpiresAt:u}:");
            await context.Output.WriteLineAsync(address is null ? link.Path : link.AddressOn(address));
            return ExitCodes.SUCCESS;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Admin-link command could not issue a link for Email={Email}", email);
            return ExitCodes.FAILURE;
        }
    }

    /// <summary><paramref name="answer" /> as a Hasana address, or null when it is not an http or https address.</summary>
    private static Uri? AddressOf(string answer) =>
        Uri.TryCreate(answer, UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? address
            : null;
}
