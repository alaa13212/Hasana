using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is an IANA time zone, such as Asia/Riyadh.</summary>
public sealed class IanaTimeZoneAttribute() : RefusalAttributeBase(Refusal.UnknownTimeZone)
{
    public override bool IsValid(object? value) =>
        value is string id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? zone) && zone.HasIanaId;
}
