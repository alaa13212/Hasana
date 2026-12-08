namespace Hasana.Server;

/// <summary>The process settings whoever runs an install sets in the environment, such as <c>Hasana__Role=worker</c>.</summary>
internal static class InstallConfiguration
{
    private const string ROLE_KEY = "Hasana:Role";
    private const string MIGRATE_ON_START_KEY = "Hasana:MigrateOnStart";

    public static ProcessRole ReadRole(IConfiguration configuration)
    {
        ProcessRole role = configuration.GetValue(ROLE_KEY, ProcessRole.All);
        if (!Enum.IsDefined(role))
            throw new InvalidOperationException($"Set Hasana__Role to all, web or worker, not {configuration[ROLE_KEY]}.");

        return role;
    }

    public static bool ShouldMigrateOnStart(IConfiguration configuration) => configuration.GetValue(MIGRATE_ON_START_KEY, true);
}
