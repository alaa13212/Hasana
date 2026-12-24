namespace Hasana.Application.Forms;

/// <summary>Where a Form is filled in.</summary>
public static class FormLink
{
    /// <summary>The path a Form's page extends with its id.</summary>
    public const string ROOT = "/forms";

    /// <summary>The path of the page where a Form is filled in.</summary>
    public static string PathOf(long formId) => $"{ROOT}/{formId}";
}
