using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Common.Query;

/// <summary>
/// Shared expression-building helpers used by generated query extensions to
/// translate filter unions, sorting, and <see cref="Present{T}"/> projections
/// into EF Core-translatable LINQ expressions.
/// </summary>
public static class QueryExpressions
{
    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private static readonly MethodInfo StringStartsWithMethod =
        typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;

    private static readonly MethodInfo StringEndsWithMethod =
        typeof(string).GetMethod(nameof(string.EndsWith), [typeof(string)])!;

    private static readonly MethodInfo StringToLowerMethod =
        typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;

    private static readonly MethodInfo EfLikeMethod =
        typeof(DbFunctionsExtensions).GetMethod(
            nameof(DbFunctionsExtensions.Like),
            [typeof(DbFunctions), typeof(string), typeof(string)])!;

    private static readonly MethodInfo? NpgsqlILikeMethod = ResolveNpgsqlILike();

    private static readonly MethodInfo EnumerableContainsDefinition =
        typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2);

    public static Expression Compare(Expression left, ExpressionType comparison, object? value)
    {
        var right = BuildConstant(value, left.Type);
        return Expression.MakeBinary(comparison, left, right);
    }

    public static Expression Between(Expression left, object min, object max)
    {
        var gte = Compare(left, ExpressionType.GreaterThanOrEqual, min);
        var lte = Compare(left, ExpressionType.LessThanOrEqual, max);
        return Expression.AndAlso(gte, lte);
    }

    public static Expression In<T>(Expression left, IReadOnlyList<T> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
        {
            return Expression.Constant(false);
        }

        // Convert to a concrete array of the non-nullable element type so EF Core
        // + Npgsql parameterizes it as `= ANY (@p)`.
        var array = values as T[] ?? [.. values];
        var containsMethod = EnumerableContainsDefinition.MakeGenericMethod(typeof(T));
        var arrayExpr = Expression.Constant(array, typeof(IEnumerable<T>));

        if (Nullable.GetUnderlyingType(left.Type) is not null)
        {
            var hasValue = Expression.Property(left, "HasValue");
            var unwrapped = Expression.Property(left, "Value");
            return Expression.AndAlso(hasValue, Expression.Call(null, containsMethod, arrayExpr, unwrapped));
        }

        return Expression.Call(null, containsMethod, arrayExpr, left);
    }

    public static Expression NotIn<T>(Expression left, IReadOnlyList<T> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
        {
            return Expression.Constant(true);
        }

        var array = values as T[] ?? [.. values];
        var containsMethod = EnumerableContainsDefinition.MakeGenericMethod(typeof(T));
        var arrayExpr = Expression.Constant(array, typeof(IEnumerable<T>));

        if (Nullable.GetUnderlyingType(left.Type) is not null)
        {
            var hasValue = Expression.Property(left, "HasValue");
            var unwrapped = Expression.Property(left, "Value");
            return Expression.OrElse(
                Expression.Not(hasValue),
                Expression.Not(Expression.Call(null, containsMethod, arrayExpr, unwrapped)));
        }

        return Expression.Not(Expression.Call(null, containsMethod, arrayExpr, left));
    }

    public static Expression StringContains(Expression left, string value) =>
        CallStringMethod(left, StringContainsMethod, value);

    public static Expression CollectionContains<T>(Expression left, T value)
    {
        var containsMethod = EnumerableContainsDefinition.MakeGenericMethod(typeof(T));
        var notNull = Expression.NotEqual(left, Expression.Constant(null, left.Type));
        var call = Expression.Call(null, containsMethod, left, Expression.Constant(value, typeof(T)));
        return Expression.AndAlso(notNull, call);
    }

    public static Expression StringStartsWith(Expression left, string value) =>
        CallStringMethod(left, StringStartsWithMethod, value);

    public static Expression StringEndsWith(Expression left, string value) =>
        CallStringMethod(left, StringEndsWithMethod, value);

    public static Expression Like(Expression left, string pattern) =>
        Expression.Call(
            null,
            EfLikeMethod,
            Expression.Constant(EF.Functions),
            left,
            Expression.Constant(pattern, typeof(string)));

    public static Expression ILike(Expression left, string pattern)
    {
        if (NpgsqlILikeMethod is not null)
        {
            return Expression.Call(
                null,
                NpgsqlILikeMethod,
                Expression.Constant(EF.Functions),
                left,
                Expression.Constant(pattern, typeof(string)));
        }

        var loweredLeft = Expression.Call(left, StringToLowerMethod);
        return Expression.Call(
            null,
            EfLikeMethod,
            Expression.Constant(EF.Functions),
            loweredLeft,
            Expression.Constant(pattern.ToLowerInvariant(), typeof(string)));
    }

    public static Expression IsNull(Expression left, bool isNull)
    {
        var nullConstant = Expression.Constant(null, left.Type);
        return isNull
            ? Expression.Equal(left, nullConstant)
            : Expression.NotEqual(left, nullConstant);
    }

    public static MemberAssignment BindPresent<TValue>(
        Expression entityExpression,
        string entityPropertyName,
        PropertyInfo projectionProperty)
    {
        var entityAccess = Expression.Property(entityExpression, entityPropertyName);
        return BindPresentValue<TValue>(entityAccess, projectionProperty);
    }

    public static MemberAssignment BindPresentValue<TValue>(
        Expression valueExpression,
        PropertyInfo projectionProperty)
    {
        var valueCtor = typeof(Value<TValue>).GetConstructor([typeof(TValue)])!;
        var presentCtor = typeof(Present<TValue>).GetConstructor([typeof(Value<TValue>)])!;

        var newValue = Expression.New(valueCtor, valueExpression);
        var newPresent = Expression.New(presentCtor, newValue);
        return Expression.Bind(projectionProperty, newPresent);
    }

    public static Expression ApplyEnumerableOrder<TEntity, TKey>(
        Expression source,
        Expression<Func<TEntity, TKey>> keySelector,
        OrderDirection direction,
        bool isFirst)
    {
        var methodName = isFirst
            ? (direction == OrderDirection.Desc ? nameof(Enumerable.OrderByDescending) : nameof(Enumerable.OrderBy))
            : (direction == OrderDirection.Desc ? nameof(Enumerable.ThenByDescending) : nameof(Enumerable.ThenBy));

        return Expression.Call(
            typeof(Enumerable),
            methodName,
            [typeof(TEntity), typeof(TKey)],
            source,
            keySelector);
    }

    public static Expression BuildCollectionInclude<TChild, TChildProjection>(
        Expression collectionAccess,
        Expression<Func<TChild, bool>>? filter,
        Func<Expression, Expression> applyOrder,
        int offset,
        int limit,
        Expression<Func<TChild, TChildProjection>> projection)
    {
        ArgumentNullException.ThrowIfNull(applyOrder);

        var current = collectionAccess;

        if (filter is not null)
        {
            current = Expression.Call(
                typeof(Enumerable),
                nameof(Enumerable.Where),
                [typeof(TChild)],
                current,
                filter);
        }

        current = applyOrder(current);

        if (offset > 0)
        {
            current = Expression.Call(
                typeof(Enumerable),
                nameof(Enumerable.Skip),
                [typeof(TChild)],
                current,
                Expression.Constant(offset));
        }

        current = Expression.Call(
            typeof(Enumerable),
            nameof(Enumerable.Take),
            [typeof(TChild)],
            current,
            Expression.Constant(limit));

        current = Expression.Call(
            typeof(Enumerable),
            nameof(Enumerable.Select),
            [typeof(TChild), typeof(TChildProjection)],
            current,
            projection);

        return Expression.Call(
            typeof(Enumerable),
            nameof(Enumerable.ToList),
            [typeof(TChildProjection)],
            current);
    }

    public static IOrderedQueryable<TEntity> ApplyOrder<TEntity, TKey>(
        IQueryable<TEntity> source,
        Expression<Func<TEntity, TKey>> keySelector,
        OrderDirection direction,
        bool isFirst)
    {
        if (isFirst)
        {
            return direction == OrderDirection.Desc
                ? source.OrderByDescending(keySelector)
                : source.OrderBy(keySelector);
        }

        var ordered = (IOrderedQueryable<TEntity>)source;
        return direction == OrderDirection.Desc
            ? ordered.ThenByDescending(keySelector)
            : ordered.ThenBy(keySelector);
    }

    private static BinaryExpression CallStringMethod(Expression left, MethodInfo method, string value)
    {
        var notNull = Expression.NotEqual(left, Expression.Constant(null, typeof(string)));
        var call = Expression.Call(left, method, Expression.Constant(value, typeof(string)));
        return Expression.AndAlso(notNull, call);
    }

    private static Expression BuildConstant(object? value, Type targetType)
    {
        if (value is null)
        {
            return Expression.Constant(null, targetType);
        }

        var valueType = value.GetType();
        if (valueType == targetType)
        {
            return Expression.Constant(value, targetType);
        }

        return Expression.Convert(Expression.Constant(value, valueType), targetType);
    }

    private static MethodInfo? ResolveNpgsqlILike()
    {
        var type = Type.GetType(
            "Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions, Npgsql.EntityFrameworkCore.PostgreSQL",
            throwOnError: false);

        return type?.GetMethod(
            "ILike",
            BindingFlags.Public | BindingFlags.Static,
            [typeof(DbFunctions), typeof(string), typeof(string)]);
    }
}
