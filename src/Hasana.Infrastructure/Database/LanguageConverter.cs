using Hasana.Domain.Localisation;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Hasana.Infrastructure.Database;

/// <summary>Stores a <see cref="Language" /> as its code, reading an unlisted code as the workspace default.</summary>
internal sealed class LanguageConverter() : ValueConverter<Language, string>(
    language => language.Code,
    code => Language.Find(code) ?? Language.WORKSPACE_DEFAULT)
{
    /// <summary>The longest code a language column holds.</summary>
    public const int MAX_LENGTH = 10;
}
