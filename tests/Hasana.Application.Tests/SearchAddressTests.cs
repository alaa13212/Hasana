using Hasana.Application.Filtering;
using Hasana.Application.Reports;
using Hasana.Application.Search;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Tests;

public sealed class SearchAddressTests
{
    [Fact]
    public void A_search_reopens_exactly_from_its_address()
    {
        FilterGroup filter = new() { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = ["me"] }] };
        SearchQuery query = new("rig & cape", filter, new SearchScope(SearchScopeKind.Intake, 12), SearchKind.Task);

        SearchQuery read = SearchAddress.Read(new Uri("https://hasana.test" + SearchAddress.Write(query)).Query);

        Assert.Equal(("rig & cape", SearchKind.Task, new SearchScope(SearchScopeKind.Intake, 12)), (read.Text, read.Kind, read.Scope));
        Assert.Equal(FilterAddress.Write(filter), FilterAddress.Write(read.Where));
    }

    [Fact]
    public void A_number_of_a_Report_reopens_exactly_from_its_address()
    {
        ReportCondition number = new()
        {
            Subject = new ReportSubject(ReportSubjectKind.Team, 3),
            Dates = new ReportDates(new DateOnly(2026, 9, 9), new DateOnly(2026, 12, 8)),
            Number = ReportNumber.Late,
            By = new ReportGroupBy(ReportGrouping.ReviewType),
            Row = ReportRowKey.Of(new ReviewTypeAndKind(ReviewKind.WorkReview, "Art & sound", string.Empty, DeliverableCarries.Link)),
        };

        Assert.Equal(number, SearchAddress.Read(new Uri("https://hasana.test" + SearchAddress.Write(new SearchQuery("rig", Report: number))).Query).Report);
        Assert.True(number.IsValid);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"personId\":3}")]
    [InlineData("{\"personId\":3,\"dates\":{\"from\":\"2026-09-09\",\"to\":\"2026-12-08\"},\"number\":\"Late\",\"isGiven\":true}")]
    [InlineData("{\"personId\":3,\"dates\":{\"from\":\"2026-09-09\",\"to\":\"2026-12-08\"},\"row\":{\"kind\":\"None\"}}")]
    [InlineData("{\"personId\":3,\"dates\":{\"from\":\"2026-09-09\",\"to\":\"2026-12-08\"},\"number\":77}")]
    public void A_changed_number_of_a_Report_is_kept_as_an_invalid_one_and_never_dropped(string text)
    {
        SearchQuery read = SearchAddress.Read("?q=rig&report=" + Uri.EscapeDataString(text));

        Assert.True(read.IsTasksOnly);
        Assert.False(read.Report!.IsValid);
    }

    [Fact]
    public void An_address_holds_only_what_the_search_has_and_always_its_words()
    {
        Assert.Equal("/search?q=", SearchAddress.Write(new SearchQuery(string.Empty)));
        Assert.Equal("/search?q=rig&scope=project%3A3", SearchAddress.Write(new SearchQuery("rig", Scope: new SearchScope(SearchScopeKind.Project, 3))));
    }

    [Theory]
    [InlineData("project:3", SearchScopeKind.Project, 3)]
    [InlineData("TEAM:7", SearchScopeKind.Team, 7)]
    [InlineData("intake:1", SearchScopeKind.Intake, 1)]
    public void A_scope_is_a_kind_and_an_id(string text, SearchScopeKind kind, long id) => Assert.Equal(new SearchScope(kind, id), SearchScope.Read(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("project")]
    [InlineData("project:")]
    [InlineData("project:-1")]
    [InlineData("project:x")]
    [InlineData("person:3")]
    [InlineData("9:3")]
    [InlineData("project:3:4")]
    public void Text_that_is_not_a_scope_reads_as_none(string? text) => Assert.Null(SearchScope.Read(text));

    [Fact]
    public void What_an_address_names_wrongly_is_left_out_and_the_rest_is_kept()
    {
        SearchQuery read = SearchAddress.Read("?q=rig&kind=nonsense&filter=%7Bnot&scope=planet%3A1");

        Assert.Equal(("rig", null, null, null), (read.Text, read.Kind, read.Where, read.Scope));
        Assert.False(read.IsTasksOnly);
    }

    [Fact]
    public void Operators_typed_in_the_words_of_an_address_become_conditions_and_a_value_naming_nobody_stays_words()
    {
        SearchQuery read = SearchAddress.Read("?q=assignee%3Ame%20is%3Aopen%20project%3Ax%20rig");

        Assert.Equal("project:x rig", read.Text);
        Assert.Equal([FilterField.Assignee, FilterField.Status], read.Where!.Conditions.Select(condition => condition.Field));
        Assert.True(read.IsTasksOnly);
    }
}
