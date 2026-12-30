namespace Hasana.Application.Portfolios;

/// <summary>A way the projects of a portfolio are counted: by their status, or as late.</summary>
public enum PortfolioStanding
{
    OnTrack,
    AtRisk,
    OffTrack,
    OnHold,

    /// <summary>Complete or Dropped.</summary>
    Ended,

    /// <summary>A Delivery project without a status.</summary>
    Unsaid,

    /// <summary>An open Delivery project past its Target finish, whatever it said.</summary>
    Late,
}
