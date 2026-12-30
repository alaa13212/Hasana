using Hasana.Application.Activity;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A description change as its dialog shows it.</summary>
/// <param name="Sentence">The words that tell who changed it and what.</param>
/// <param name="Diff">What it added and removed; null while that is not read.</param>
public sealed record ShownDescriptionChange(RenderFragment Sentence, DateTimeOffset At, DescriptionDiff? Diff = null);
