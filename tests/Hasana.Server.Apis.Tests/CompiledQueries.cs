using System.Collections.Concurrent;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

#pragma warning disable EF9100 // Experimental, but compiling the constants of every query took the run several seconds.
namespace Hasana.Server.Apis.Tests;

/// <summary>The queries EF Core compiled for any context of the run, each kept for the whole run and found without a lock.</summary>
internal sealed class CompiledQueries : IMemoryCache
{
    private static readonly CompiledQueries ALL = new();

    private readonly ConcurrentDictionary<object, object?> _queries = new();

    /// <summary>Has the contexts of <paramref name="options" /> compile no query another context did.</summary>
    public static DbContextOptionsBuilder Share(DbContextOptionsBuilder options) => options.UseMemoryCache(ALL).ReplaceService<ILiftableConstantProcessor, InterpretedConstants>();

    public bool TryGetValue(object key, out object? value) => _queries.TryGetValue(key, out value);

    public ICacheEntry CreateEntry(object key) => new Entry(_queries, key);

    public void Remove(object key) => _queries.TryRemove(key, out _);

    public void Dispose()
    {
    }

    private sealed class Entry(ConcurrentDictionary<object, object?> queries, object key) : ICacheEntry
    {
        public object Key => key;

        public object? Value { get; set; }

        public DateTimeOffset? AbsoluteExpiration { get; set; }

        public TimeSpan? AbsoluteExpirationRelativeToNow { get; set; }

        public TimeSpan? SlidingExpiration { get; set; }

        public IList<IChangeToken> ExpirationTokens { get; } = [];

        public IList<PostEvictionCallbackRegistration> PostEvictionCallbacks { get; } = [];

        public CacheItemPriority Priority { get; set; }

        public long? Size { get; set; }

        public void Dispose() => queries[key] = Value;
    }

    /// <summary>Looks up the constants of a query, each of which is read once, without compiling the expression that says where it is to machine code.</summary>
    private sealed class InterpretedConstants(
        ShapedQueryCompilingExpressionVisitorDependencies dependencies,
        RelationalShapedQueryCompilingExpressionVisitorDependencies relational,
        RelationalCommandBuilderDependencies commands) : RelationalLiftableConstantProcessor(dependencies, relational, commands)
    {
        private readonly RelationalMaterializerLiftableConstantContext _context = new(dependencies, relational, commands);

        protected override ConstantExpression InlineConstant(LiftableConstantExpression constant) => constant.ResolverExpression switch
        {
            Expression<Func<RelationalMaterializerLiftableConstantContext, object>> find => Expression.Constant(find.Compile(true)(_context), constant.Type),
            Expression<Func<MaterializerLiftableConstantContext, object>> find => Expression.Constant(find.Compile(true)(_context), constant.Type),
            _ => base.InlineConstant(constant),
        };
    }
}
#pragma warning restore EF9100
