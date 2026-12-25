namespace Hasana.Application.Forms;

/// <summary>Where a Form is filled in.</summary>
public static class FormLink
{
    /// <summary>The path a Form's page extends with the key of its link.</summary>
    public const string ROOT = "/forms";

    /// <summary>The path of the page where the Form whose link has <paramref name="key" /> is filled in.</summary>
    public static string PathOf(Guid key) => $"{ROOT}/{key}";

    /// <summary>Whether <paramref name="path" /> is that of a page where a Form is filled in, with the key it names, empty for one that is no key.</summary>
    public static bool TryRead(string path, out Guid key)
    {
        key = Guid.Empty;
        if (!path.StartsWith($"{ROOT}/", StringComparison.OrdinalIgnoreCase))
            return false;

        _ = Guid.TryParse(path[(ROOT.Length + 1)..], out key);
        return true;
    }
}
