namespace Hasana.Domain.Reviews;

/// <summary>Why a deliverable's link or pull request address does not suit its kind.</summary>
public enum KindDenial
{
    MissingLink,

    NotAWebAddress,

    OtherHost,

    MissingPullRequest,

    CarriesOther,
}
