using Hasana.Application.Refusals;

namespace Hasana.Server.Apis.Agents;

/// <summary>The sentences the app shows for refusals.</summary>
public interface IRefusalTexts
{
    /// <summary>The English sentence of <paramref name="refusal" />.</summary>
    string EnglishOf(Refusal refusal);
}
