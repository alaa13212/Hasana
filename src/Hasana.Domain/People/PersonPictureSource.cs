namespace Hasana.Domain.People;

/// <summary>Where a Person picture came from; listed in order of precedence.</summary>
public enum PersonPictureSource
{
    /// <summary>The person uploaded it.</summary>
    Upload = 0,

    /// <summary>The person's account at the connected sign-in provider has it.</summary>
    Provider = 1,
}
