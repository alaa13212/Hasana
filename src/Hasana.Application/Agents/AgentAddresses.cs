namespace Hasana.Application.Agents;

/// <summary>Where agents and their clients reach Hasana, under the address people open it at.</summary>
public static class AgentAddresses
{
    /// <summary>The MCP endpoint.</summary>
    public const string MCP_PATH = "/mcp";

    /// <summary>The consent page a client sends the person to.</summary>
    public const string AUTHORIZE_PATH = "/oauth/authorize";

    public const string TOKEN_PATH = "/oauth/token";
    public const string REVOCATION_PATH = "/oauth/revoke";
    public const string REGISTRATION_PATH = "/oauth/register";
    public const string RESOURCE_METADATA_PATH = "/.well-known/oauth-protected-resource";
    public const string SERVER_METADATA_PATH = "/.well-known/oauth-authorization-server";
}
