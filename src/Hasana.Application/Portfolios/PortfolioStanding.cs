namespace Hasana.Application.Portfolios;

/// <summary>A way the projects of a portfolio are counted: by what their latest Status update says, or as late.</summary>
public enum PortfolioStanding
{
    OnTrack,
    AtRisk,
    OffTrack,
    OnHold,

    /// <summary>Complete or Dropped.</summary>
    Ended,

    /// <summary>A Delivery project before its first Status update.</summary>
    Unsaid,

    /// <summary>An open Delivery project past its Target finish, whatever it said.</summary>
    Late,
}
