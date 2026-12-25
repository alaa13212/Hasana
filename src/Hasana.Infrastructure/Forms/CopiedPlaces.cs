using Hasana.Application.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>What the project of a Form has for answers to fill, and what the project the Form is copied to has.</summary>
internal readonly record struct CopiedPlaces(FormTaskPlaces Own, FormTaskPlaces Other);
