using System.Resources;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Import;

/// <summary>The words Hasana writes of its own among what an import brings in, in every listed language.</summary>
internal static class ImportStrings
{
    private static readonly ResourceManager STRINGS = new(typeof(ImportStrings));

    /// <summary>What a verdict without words in Asana says, in <paramref name="language" />.</summary>
    public static string WordlessVerdict(Language language) => STRINGS.GetString("WordlessVerdict", language.CreateCulture())!;
}
