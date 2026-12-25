namespace Hasana.Infrastructure.Secrets;

/// <summary>Seals values into states that go through another site and back, each opened only by the person who sealed it and until it expires.</summary>
internal interface IPersonalStates
{
    /// <summary>A state for the signed-in person that holds <paramref name="value" />.</summary>
    string Seal(StatePurpose purpose, string value);

    /// <summary>The value <paramref name="state" /> holds; refuses as <paramref name="purpose" /> says one that was not sealed for it, is another person's or has expired.</summary>
    string Open(StatePurpose purpose, string state);
}
