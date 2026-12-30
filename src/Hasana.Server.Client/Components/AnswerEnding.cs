namespace Hasana.Server.Client.Components;

/// <summary>Why a Decision request no longer takes the answer the person was writing.</summary>
public enum AnswerEnding
{
    /// <summary>The question was withdrawn.</summary>
    Withdrawn,

    /// <summary>The question was answered already.</summary>
    Answered,

    /// <summary>The question waits for somebody else, or the person can no longer read it.</summary>
    NotAsked,
}
