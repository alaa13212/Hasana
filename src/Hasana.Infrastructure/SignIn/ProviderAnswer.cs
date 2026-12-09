using Hasana.Application.SignIn;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The authorization code the provider sent back, with the ticket of the sign-in it answers.</summary>
internal readonly record struct ProviderAnswer(ProviderSignInTicket Ticket, string Code);
