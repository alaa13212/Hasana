using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>What a <see cref="FormBuilderView" /> is made of: the Form, its introduction with the names it mentions, and the words a question for the Requested date starts with.</summary>
public readonly record struct FormBuilderReadout(Form Form, string Introduction, string RequestedDateQuestion);
