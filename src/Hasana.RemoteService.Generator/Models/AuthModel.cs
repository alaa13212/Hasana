namespace Hasana.RemoteService.Generator.Models;

/// <summary>The <c>[Authorize]</c> and <c>[AllowAnonymous]</c> attributes on a method, or else on its interface.</summary>
internal sealed record AuthModel(bool IsAnonymous, bool IsAuthorized, string? Roles, string? Policy)
{
    public static readonly AuthModel NONE = new(false, false, null, null);

    public bool HasAny => IsAnonymous || IsAuthorized;
}
