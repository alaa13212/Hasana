using Hasana.Application.SignIn;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Signs people in through the sign-in provider, joining each to the person with their verified email.</summary>
internal interface IProviderSignIns
{
    Task<string> StartAsync(ProviderSignInStart start, CancellationToken cancellationToken);

    Task FinishAsync(ProviderSignInFinish finish, CancellationToken cancellationToken);
}
