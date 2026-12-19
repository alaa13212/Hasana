namespace Hasana.Domain.Projects;

/// <summary>What a Project activity entry records.</summary>
public enum ProjectActivityKind
{
    /// <summary>The Project description changed.</summary>
    DescriptionChanged,

    /// <summary>The Visibility changed, from and to the Visibility.</summary>
    VisibilityChanged,

    /// <summary>The Review rules changed.</summary>
    ReviewRulesChanged,

    /// <summary>The Project owner changed, from and to a person or nobody.</summary>
    OwnerChanged,
}
