using Hasana.Application.DependencyInjection;
using Hasana.Application.SignIn;
using Hasana.RemoteService.Server.DependencyInjection;
using Hasana.Server.Apis.AuthenticatorCodes;
using Hasana.Server.Apis.SignIn;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the versioned HTTP API, the only way in for the Blazor client, the MCP server and tests, and the
    ///     cookie sessions that sign people in to it and keep their pending provider sign-ins. Map it with the generated <c>MapRemoteServices()</c>.
    /// </summary>
    public static IServiceCollection AddServerApis(this IServiceCollection services)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(CookieSession.Configure);
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireAssertion(AuthenticatorCodeGate.AllowsAsync).Build();
            options.AddPolicy(SessionPolicy.NAME, policy => policy.RequireAuthenticatedUser());
        });
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentSession, CookieSession>();
        services.AddScoped<IPendingProviderSignIn, CookiePendingProviderSignIn>();
        return services.AddRemoteServiceServer().AddApplicationRefusals();
    }
}
