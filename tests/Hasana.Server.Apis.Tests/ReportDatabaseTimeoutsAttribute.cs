using System.Reflection;
using Npgsql;
using Xunit.v3;

[assembly: Hasana.Server.Apis.Tests.ReportDatabaseTimeouts]

namespace Hasana.Server.Apis.Tests;

/// <summary>Adds what <see cref="SlowStatementWatch" /> saw to the output of a test that failed with a timeout or an error of the database connection.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class ReportDatabaseTimeoutsAttribute : BeforeAfterTestAttribute
{
    private static readonly string?[] REPORTED = [typeof(NpgsqlException).FullName, typeof(TimeoutException).FullName];

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (ReportOn(TestContext.Current.TestState) is { } report)
            TestContext.Current.TestOutputHelper?.WriteLine(report);
    }

    /// <summary>The report for a test that ended as <paramref name="state" />; null when it gets none.</summary>
    internal static string? ReportOn(TestResultState? state)
    {
        if (state?.ExceptionTypes?.Any(type => REPORTED.Contains(type)) != true)
            return null;

        return TestContext.Current.GetFixture<PostgresContainer>().AsTask().GetAwaiter().GetResult()?.SlowStatements?.Report();
    }
}
