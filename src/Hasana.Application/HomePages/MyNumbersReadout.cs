namespace Hasana.Application.HomePages;

/// <summary>What was counted of a person's own work.</summary>
public readonly record struct MyNumbersReadout
{
    public required int Open { get; init; }

    public required int Late { get; init; }

    public required int Completed { get; init; }

    public required int Owed { get; init; }

    public required int Waiting { get; init; }
}
