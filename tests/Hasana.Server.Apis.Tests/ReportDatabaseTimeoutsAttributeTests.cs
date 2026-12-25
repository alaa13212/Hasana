using Npgsql;

namespace Hasana.Server.Apis.Tests;

public sealed class ReportDatabaseTimeoutsAttributeTests
{
    [Fact]
    public void Only_a_test_that_failed_on_a_timeout_or_the_connection_gets_a_report()
    {
        Assert.NotNull(ReportOn(new NpgsqlException("Exception while reading from stream")));
        Assert.NotNull(ReportOn(new TimeoutException()));
        Assert.Null(ReportOn(new InvalidOperationException()));
        Assert.Null(ReportDatabaseTimeoutsAttribute.ReportOn(null));
    }

    private static string? ReportOn(Exception failure) => ReportDatabaseTimeoutsAttribute.ReportOn(TestResultState.FromException(0, failure));
}
