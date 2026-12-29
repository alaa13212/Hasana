using Hasana.Application.Refusals;
using Hasana.Server.Apis.Agents;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;

namespace Hasana.Server;

/// <summary>The sentences for refusals in the interface's words.</summary>
internal sealed class InterfaceRefusalTexts : IRefusalTexts
{
    public string EnglishOf(Refusal refusal) => EnglishStrings.Of(EnumStringExtensions.KeyOf(refusal));
}
