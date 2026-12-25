using System.Reflection;
using Xunit.v3;

[assembly: Hasana.Server.Apis.Tests.ReportDatabaseTimeouts]

namespace Hasana.Server.Apis.Tests;

/// <summary>Adds what <see cref="SlowStatementWatch" /> saw to the output of a test that failed with a timeout or an error of the database connection.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class ReportDatabaseTimeoutsAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        ITestContext context = TestContext.Current;
        if (context.TestState?.ExceptionTypes?.Any(type => type is "Npgsql.NpgsqlException" or "System.TimeoutException") != true)
            return;

        if (context.GetFixture<PostgresContainer>().AsTask().GetAwaiter().GetResult() is { SlowStatements: { } statements })
            context.TestOutputHelper?.WriteLine(statements.Report());
    }
}
