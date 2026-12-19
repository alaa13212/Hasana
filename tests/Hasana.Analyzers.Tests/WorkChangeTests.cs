namespace Hasana.Analyzers.Tests;

/// <summary>Saves and bulk changes of tasks and projects outside the changes module.</summary>
public sealed class WorkChangeTests
{
    private const string SAMPLE = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Hasana.Domain;
        using Microsoft.EntityFrameworkCore;

        namespace Microsoft.EntityFrameworkCore
        {
            public class DbContext
            {
                public Task<int> SaveChangesAsync() => Task.FromResult(0);
                public int SaveChanges() => 0;
                public DbSet<T> Set<T>() => null!;
                public void Add(object entity) { }
                public void Remove(object entity) { }
            }

            public class DbSet<T> : List<T>, IQueryable<T>
            {
                public Type ElementType => typeof(T);
                public System.Linq.Expressions.Expression Expression => null!;
                public IQueryProvider Provider => null!;
            }

            public static class BulkExtensions
            {
                public static Task<int> ExecuteUpdateAsync<T>(this IQueryable<T> rows) => Task.FromResult(0);
                public static Task<int> ExecuteDeleteAsync<T>(this IQueryable<T> rows) => Task.FromResult(0);
                public static int ExecuteDelete<T>(this IQueryable<T> rows) => 0;
            }
        }

        namespace Hasana.Domain
        {
            public interface IWorkRecord { }
            public interface IPlaced { int Place { get; set; } }
        }

        static class Places
        {
            public static void Number(IEnumerable<IPlaced> items) { foreach (IPlaced item in items) item.Place = 1; }
            public static void Clear<T>(this IReadOnlyList<T> items) where T : class, IPlaced { foreach (T item in items) item.Place = 0; }
        }

        class Job : IWorkRecord, IPlaced { public int Place { get; set; } public string Name { get; set; } = ""; public int Count { get; set; } public List<Job> Parts { get; } = new(); public void Close() { } }
        class Note { public string Name { get; set; } = ""; public void Close() { } }
        class Db : DbContext { public DbSet<Job> Jobs => Set<Job>(); public DbSet<Note> Notes => Set<Note>(); }

        """;

    [Theory]
    [InlineData("job.Name = \"x\"; await db.SaveChangesAsync();")]
    [InlineData("job.Count++; db.SaveChanges();")]
    [InlineData("job.Count += 1; await db.SaveChangesAsync();")]
    [InlineData("job.Close(); await db.SaveChangesAsync();")]
    [InlineData("job.Parts.Add(job); await db.SaveChangesAsync();")]
    [InlineData("db.Jobs.Add(job); await db.SaveChangesAsync();")]
    [InlineData("db.Jobs.Remove(job); await db.SaveChangesAsync();")]
    [InlineData("db.Remove(job); await db.SaveChangesAsync();")]
    [InlineData("db.Jobs.Add(new Job { Name = \"x\" }); await db.SaveChangesAsync();")]
    public async Task Saving_a_change_to_a_task_or_project_raises_HSN0021(string body)
    {
        string[] ids = await RunAsync("class S { async Task Act(Db db, Job job) { " + body + " } }");

        Assert.Equal(["HSN0021"], ids);
    }

    [Fact]
    public async Task Saving_beside_a_helper_that_makes_the_change_raises_HSN0021()
    {
        string[] ids = await RunAsync("class S { void Mark(Job job) => job.Name = \"x\"; async Task Act(Db db, Job job) { Mark(job); await db.SaveChangesAsync(); } }");

        Assert.Equal(["HSN0021"], ids);
    }

    [Theory]
    [InlineData("class Marker { public void Mark(Job job) => job.Name = \"x\"; } class S { async Task Act(Db db, Job job, Marker marker) { marker.Mark(job); await db.SaveChangesAsync(); } }")]
    [InlineData("interface IMarker { void Mark(Job job); } class Marker : IMarker { public void Mark(Job job) => job.Name = \"x\"; } class S { async Task Act(Db db, Job job, IMarker marker) { marker.Mark(job); await db.SaveChangesAsync(); } }")]
    public async Task Saving_what_another_class_changed_raises_HSN0021(string source)
    {
        string[] ids = await RunAsync(source);

        Assert.Equal(["HSN0021"], ids);
    }

    [Theory]
    [InlineData("Places.Number(jobs);")]
    [InlineData("jobs.Clear<Job>();")]
    [InlineData("IPlaced first = jobs[0]; first.Place++;")]
    public async Task Saving_a_change_made_through_an_interface_of_a_task_raises_HSN0021(string body)
    {
        string[] ids = await RunAsync("class S { async Task Act(Db db, List<Job> jobs) { " + body + " await db.SaveChangesAsync(); } }");

        Assert.Equal(["HSN0021"], ids);
    }

    [Theory]
    [InlineData("class Marker { public void Mark(Job job) => job.Name = \"x\"; } class Passer { public void Pass(Job job) => new Marker().Mark(job); } class Relay { public void Send(Job job) => new Passer().Pass(job); } class S { async Task Act(Db db, Job job) { new Relay().Send(job); await db.SaveChangesAsync(); } }")]
    [InlineData("class Walker { public void Walk(Job job, int left) { if (left > 0) Step(job, left); else job.Name = \"x\"; } void Step(Job job, int left) => Walk(job, left - 1); } class S { async Task Act(Db db, Job job) { new Walker().Walk(job, 3); await db.SaveChangesAsync(); } }")]
    public async Task Saving_a_change_made_any_number_of_calls_away_raises_HSN0021(string source)
    {
        string[] ids = await RunAsync(source);

        Assert.Equal(["HSN0021"], ids);
    }

    [Theory]
    [InlineData("Places.Number(jobs);")]
    [InlineData("Places.Renumber(jobs);")]
    public async Task Saving_beside_numbering_compiled_in_the_layer_below_raises_HSN0021(string call)
    {
        const string domain = """
            using System.Collections.Generic;

            namespace Hasana.Domain
            {
                public interface IWorkRecord { }
                public interface IPlaced { int Place { get; set; } }
                public class Job : IWorkRecord, IPlaced { public int Place { get; set; } }
                public static class Places { public static void Number(IEnumerable<IPlaced> items) { foreach (IPlaced item in items) item.Place = 1; }
                    public static void Renumber<T>(IEnumerable<T> items) where T : IPlaced { } }
            }
            """;
        string service = """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Hasana.Domain;

            namespace Microsoft.EntityFrameworkCore { public class DbContext { public Task<int> SaveChangesAsync() => Task.FromResult(0); } }

            class S { async Task Act(Microsoft.EntityFrameworkCore.DbContext db, List<Job> jobs) { CALL await db.SaveChangesAsync(); } }
            """.Replace("CALL", call);

        string[] ids = await AnalyzerRun.IdsAboveAsync(("Hasana.Domain", domain), ("Sample", service));

        Assert.Contains("HSN0021", ids);
    }

    [Fact]
    public async Task Saving_beside_numbering_a_list_of_something_that_is_no_task_or_project_raises_nothing()
    {
        const string domain = """
            using System.Collections.Generic;

            namespace Hasana.Domain
            {
                public interface IWorkRecord { }
                public interface IPlaced { int Place { get; set; } }
                public class Job : IWorkRecord, IPlaced { public int Place { get; set; } }
                public class Tag : IPlaced { public int Place { get; set; } }
                public static class Places { public static void Number(IEnumerable<IPlaced> items) { foreach (IPlaced item in items) item.Place = 1; }
                    public static void Renumber<T>(IEnumerable<T> items) where T : IPlaced { } }
            }
            """;
        const string service = """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Hasana.Domain;

            namespace Microsoft.EntityFrameworkCore { public class DbContext { public Task<int> SaveChangesAsync() => Task.FromResult(0); } }

            class S { async Task Act(Microsoft.EntityFrameworkCore.DbContext db, List<Tag> tags) { Places.Number(tags); Places.Renumber(tags); await db.SaveChangesAsync(); } }
            """;

        string[] ids = await AnalyzerRun.IdsAboveAsync(("Hasana.Domain", domain), ("Sample", service));

        Assert.DoesNotContain("HSN0021", ids);
    }

    [Theory]
    [InlineData("await db.Jobs.ExecuteUpdateAsync();")]
    [InlineData("await db.Jobs.Where(job => job.Count > 0).ExecuteDeleteAsync();")]
    [InlineData("db.Jobs.ExecuteDelete();")]
    public async Task Changing_tasks_or_projects_in_bulk_raises_HSN0022(string body)
    {
        string[] ids = await RunAsync("class S { async Task Act(Db db) { " + body + " await Task.CompletedTask; } }");

        Assert.Equal(["HSN0022"], ids);
    }

    [Theory]
    [InlineData("class S { async Task Act(Db db, Note note) { note.Name = \"x\"; note.Close(); db.Notes.Add(note); await db.SaveChangesAsync(); await db.Notes.ExecuteDeleteAsync(); } }")]
    [InlineData("class S { void Act(Db db, Job job) { job.Name = \"x\"; db.Jobs.Add(job); } }")]
    [InlineData("class S { async Task Act(Db db, Job job, Note note) { string name = job.Name; note.Name = name; int count = db.Jobs.Count(); await db.SaveChangesAsync(); } }")]
    [InlineData("namespace Hasana.Infrastructure.Changes { class S { async Task Act(Db db, Job job) { job.Name = \"x\"; await db.SaveChangesAsync(); await db.Jobs.ExecuteDeleteAsync(); } } }")]
    public async Task Other_saves_and_the_changes_module_raise_nothing(string source)
    {
        string[] ids = await RunAsync(source);

        Assert.Empty(ids);
    }

    private static async Task<string[]> RunAsync(string source)
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/S.cs", SAMPLE + source));
        return ids.Where(id => id is "HSN0021" or "HSN0022").ToArray();
    }
}
