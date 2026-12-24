using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A part of the name a Form gives its tasks as it is saved, with the key of the question whose answer it is; null for the other kinds.</summary>
public sealed record FormNamePartForm(FormNamePartKind Kind, Guid? Question = null);
