namespace Hasana.Application.Agents;

/// <summary>A request of a client the authorization server refuses, with the OAuth error code and words for the client.</summary>
public sealed class OAuthException(string error, string description) : Exception(description)
{
    public const string INVALID_REQUEST = "invalid_request";
    public const string INVALID_CLIENT = "invalid_client";
    public const string INVALID_GRANT = "invalid_grant";
    public const string INVALID_TARGET = "invalid_target";
    public const string INVALID_SCOPE = "invalid_scope";
    public const string UNSUPPORTED_GRANT_TYPE = "unsupported_grant_type";
    public const string UNSUPPORTED_RESPONSE_TYPE = "unsupported_response_type";
    public const string INVALID_REDIRECT_URI = "invalid_redirect_uri";
    public const string INVALID_CLIENT_METADATA = "invalid_client_metadata";
    public const string ACCESS_DENIED = "access_denied";

    public string Error { get; } = error;
}
