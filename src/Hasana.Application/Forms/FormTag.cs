namespace Hasana.Application.Forms;

/// <summary>A Tag an option of a Form may add, and whether the Form's project lists it now; one it does not is added to no task.</summary>
public sealed record FormTag(long Id, string Name, bool IsListed);
