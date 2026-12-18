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

    private static Expression<Func<T, bool>> Join<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second, Func<Expression, Expression, BinaryExpression> operation)
    {
        ParameterExpression item = first.Parameters[0];
        Expression body = new Rebinder(second.Parameters[0], item).Visit(second.Body);
        return Expression.Lambda<Func<T, bool>>(operation(first.Body, body), item);
    }

    private sealed class Rebinder(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
