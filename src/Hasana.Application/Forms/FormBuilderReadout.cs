using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>What a <see cref="FormBuilderView" /> is made of: the Form, its introduction with the names it mentions, the words the questions a Form starts with have, and what answers can fill.</summary>
public readonly record struct FormBuilderReadout(Form Form, string Introduction, FormStartingWords Words, FormTaskPlaces Places);
