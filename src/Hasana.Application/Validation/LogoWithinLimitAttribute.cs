using Hasana.Application.Branding;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is absent, or a logo file of at most <see cref="LogoUpload.SIZE_LIMIT" /> bytes.</summary>
public sealed class LogoWithinLimitAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is not LogoUpload upload || upload.Content.Length <= LogoUpload.SIZE_LIMIT;
}
