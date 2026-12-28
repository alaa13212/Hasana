namespace Hasana.Domain.People;

/// <summary>Where a Person picture came from; listed in order of precedence.</summary>
public enum PersonPictureSource
{
    /// <summary>The person uploaded it.</summary>
    Upload,

    /// <summary>The person's photo in Asana, which an import brought in.</summary>
    Asana = 2,
}
