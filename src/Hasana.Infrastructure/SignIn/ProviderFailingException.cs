using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.SignIn;

/// <summary>A refusal that shows that the sign-in provider fails: nobody can sign in through it.</summary>
internal sealed class ProviderFailingException(Refusal reason) : RefusedException(reason);
