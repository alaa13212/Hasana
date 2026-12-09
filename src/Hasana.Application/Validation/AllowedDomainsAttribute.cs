using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Application.Validation;

/// <summary>The answer lists at least one email domain, such as alnoor.example, and nothing that is not a domain.</summary>
public sealed class AllowedDomainsAttribute() : RefusalAttributeBase(Refusal.InvalidAllowedDomains)
{
    public override bool IsValid(object? value) =>
        value is string text && EmailDomain.ParseList(text) is { Count: > 0 } domains && domains.All(EmailDomain.IsValid);
}
