using Hasana.Application.Sections;

namespace Hasana.Server.Client.Extensions;

/// <summary>The calls that change the sections of one kind of owner: renaming, moving and removing.</summary>
public sealed record SectionCalls(
    Func<RenameSectionForm, CancellationToken, Task> Rename,
    Func<MoveSectionForm, CancellationToken, Task> Move,
    Func<RemoveSectionForm, CancellationToken, Task> Remove);
