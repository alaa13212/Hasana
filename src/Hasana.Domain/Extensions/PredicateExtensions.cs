using System.Linq.Expressions;

namespace Hasana.Domain.Extensions;

/// <summary>Joins predicates the database runs.</summary>
public static class PredicateExtensions
{
    /// <summary>Whether <paramref name="first" /> or <paramref name="second" /> holds.</summary>
    public static Expression<Func<T, bool>> Or<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second) => first.Join(second, Expression.OrElse);

    /// <summary>Whether <paramref name="first" /> and <paramref name="second" /> both hold.</summary>
    public static Expression<Func<T, bool>> And<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second) => first.Join(second, Expression.AndAlso);

    /// <summary>Whether <paramref name="predicate" /> does not hold.</summary>
    public static Expression<Func<T, bool>> Not<T>(this Expression<Func<T, bool>> predicate) =>
        Expression.Lambda<Func<T, bool>>(Expression.Not(predicate.Body), predicate.Parameters);

    /// <summary>Whether <paramref name="predicate" /> holds with <paramref name="argument" /> as its second argument, which the database receives as a parameter.</summary>
    public static Expression<Func<T, bool>> With<T, TArgument>(this Expression<Func<T, TArgument, bool>> predicate, TArgument argument)
    {
        Expression<Func<TArgument>> captured = () => argument;
        return Expression.Lambda<Func<T, bool>>(new Rebinder(predicate.Parameters[1], captured.Body).Visit(predicate.Body), predicate.Parameters[0]);
    }

    /// <summary>Whether <paramref name="predicate" /> holds for what <paramref name="part" /> picks from an item.</summary>
    public static Expression<Func<T, bool>> Of<T, TPart>(this Expression<Func<TPart, bool>> predicate, Expression<Func<T, TPart>> part) =>
        Expression.Lambda<Func<T, bool>>(new Rebinder(predicate.Parameters[0], part.Body).Visit(predicate.Body), part.Parameters);

    /// <summary><paramref name="sum" />, with <paramref name="added" /> more where <paramref name="predicate" /> holds.</summary>
    public static Expression<Func<T, long>> Plus<T>(this Expression<Func<T, long>> sum, Expression<Func<T, bool>> predicate, long added)
    {
        ParameterExpression item = sum.Parameters[0];
        Expression holds = new Rebinder(predicate.Parameters[0], item).Visit(predicate.Body);
        return Expression.Lambda<Func<T, long>>(Expression.Add(sum.Body, Expression.Condition(holds, Expression.Constant(added), Expression.Constant(0L))), item);
    }

    private static Expression<Func<T, bool>> Join<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second, Func<Expression, Expression, BinaryExpression> operation)
    {
        ParameterExpression item = first.Parameters[0];
        Expression body = new Rebinder(second.Parameters[0], item).Visit(second.Body);
        return Expression.Lambda<Func<T, bool>>(operation(first.Body, body), item);
    }

    private sealed class Rebinder(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
