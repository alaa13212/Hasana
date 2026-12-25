using Hasana.Application.Filtering;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>What a <see cref="FormBuilderView" /> is made of: the Form, its introduction with the names it mentions, the words the questions a Form starts with have, what answers can fill, and every team.</summary>
/// <param name="CanOpenToAnyone">Whether the organisation lets Forms be opened to anyone.</param>
/// <param name="CanTakeOutsideFiles">Whether the install takes files from people without an account.</param>
public readonly record struct FormBuilderReadout(Form Form, string Introduction, FormStartingWords Words, FormTaskPlaces Places, IReadOnlyList<FilterChoice> Teams, bool CanOpenToAnyone,
    bool CanTakeOutsideFiles);
