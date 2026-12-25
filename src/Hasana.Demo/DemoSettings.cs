using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Extensions;
using Npgsql;

namespace Hasana.Demo;

/// <summary>How this demo site is set up, read from the environment.</summary>
/// <param name="ConnectionString">The connection string of the site's database.</param>
/// <param name="DataPath">The file of demo data a reset fills the site from.</param>
internal sealed record DemoSettings(string ConnectionString, string DataPath)
{
    private const string CONNECTION_KEY = "ConnectionStrings:Hasana";
    private const string DATA_KEY = "Demo:Data";
    private const string ACCESS_CODE_KEY = "Demo:AccessCode";
    private const string MANAGE_CODE_KEY = "Demo:ManageCode";
    private const string SAMPLE_DATA = "sample.json";

    /// <summary>The code a visitor gives before they choose a person; null when anyone may choose.</summary>
    public string? AccessCode { get; init; }

    /// <summary>The code that opens backups and resets in the browser; null when only the command line does them.</summary>
    public string? ManageCode { get; init; }

    /// <summary>The Azure Blob connection string and container of the attached files; null when they are kept elsewhere, where backups leave them out.</summary>
    public DemoFiles? Files { get; init; }

    /// <summary>The name of the site's database.</summary>
    public string Database => new NpgsqlConnectionStringBuilder(ConnectionString).Database!;

    public static DemoSettings Read(IConfiguration configuration) => new(configuration.RequireSetting(CONNECTION_KEY), configuration.FindSetting(DATA_KEY) ?? Path.Combine(AppContext.BaseDirectory, SAMPLE_DATA))
    {
        AccessCode = configuration.FindSetting(ACCESS_CODE_KEY),
        ManageCode = configuration.FindSetting(MANAGE_CODE_KEY),
        Files = AttachmentStorageSettings.ReadKind(configuration) == AttachmentStorageKind.AzureBlob
            ? new DemoFiles(configuration.RequireSetting(AzureBlobStorageSettings.CONNECTION_STRING_KEY), configuration.RequireSetting(AzureBlobStorageSettings.CONTAINER_KEY))
            : null,
    };

    /// <summary>The connection string of another database on the same server.</summary>
    public string ConnectionTo(string database) => new NpgsqlConnectionStringBuilder(ConnectionString) { Database = database }.ConnectionString;
}

/// <summary>Where the demo site keeps attached files in Azure Blob.</summary>
internal sealed record DemoFiles(string ConnectionString, string Container);
