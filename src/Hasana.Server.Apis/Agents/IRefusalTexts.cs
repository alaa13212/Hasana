namespace Hasana.Server.Apis.Agents;

/// <summary>The sentences the app shows for refusals.</summary>
public interface IRefusalTexts
{
    /// <summary>The English sentence of <paramref name="reason" />, a refusal or a mistake it lists.</summary>
    string EnglishOf<TReason>(TReason reason) where TReason : struct, Enum;
}
