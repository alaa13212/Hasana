using Hasana.Application.RichText;
using Hasana.Server.Client.Descriptions;

namespace Hasana.Server.Client.Offline;

/// <summary>Saves and reads a text of Hasana by its place alone.</summary>
public interface IWrittenTexts
{
    /// <summary>Saves <paramref name="save" /> as the text of <paramref name="place" />.</summary>
    Task<SavedDescription> SaveAsync(UnsentPlace place, DescriptionSave save);

    /// <summary>The description at <paramref name="place" /> as it stands.</summary>
    Task<SavedDescription> ReadAsync(UnsentPlace place);
}
