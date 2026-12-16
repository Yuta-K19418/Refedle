using System.Diagnostics;
using System.Numerics;
using Refedle.Engine.IO;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;

namespace Refedle.Engine.Filtering;

/// <summary>
/// Provides stateless, allocation-free filter evaluation for a single cell value
/// against a <see cref="FilterSpec"/>.
/// All methods accept <see cref="ReadOnlySpan{T}"/> to avoid heap allocations on the
/// hot path (invoked once per cell per row during index construction).
/// </summary>
public static class FilterEvaluator
{
    /// <summary>
    /// Evaluates a single filter condition against a raw cell value represented as a
    /// <see cref="ReadOnlySpan{T}"/> of <see cref="char"/>.
    /// Substring operators, and <see cref="FilterOperator.Equals"/> / <see cref="FilterOperator.NotEquals"/>
    /// for <see cref="ComparisonType.Text"/>, compare the text as written, ignoring case. Otherwise
    /// <paramref name="rawValue"/> and <see cref="FilterSpec.Value"/> are parsed as directed by
    /// <see cref="FilterSpec.ComparisonType"/>; a row that cannot be parsed is excluded, even for
    /// <see cref="FilterOperator.NotEquals"/>. Ordering operators always return <see langword="false"/>
    /// for <see cref="ComparisonType.Text"/>.
    /// Numeric comparison resolves per row to <see cref="ColumnType.WholeNumber"/> only when
    /// both the row value and the threshold parse as whole numbers; otherwise it falls back to
    /// <see cref="ColumnType.FloatingPoint"/> so a mixed integer/decimal pair still compares.
    /// A row value of NaN is excluded from numeric comparison. Timestamps compare as instants.
    /// </summary>
    public static bool EvaluateFilter(ReadOnlySpan<char> rawValue, FilterSpec spec)
    {
        ColumnType resolvedColumnType = spec.ComparisonType switch
        {
            ComparisonType.Text => ColumnType.Text,
            // WholeNumber only when both sides are integers; otherwise a decimal threshold
            // (e.g. "40.5") would fail long parsing and wrongly exclude an integer row.
            ComparisonType.Number => NumericParser.TryParseWholeNumber(rawValue, out _)
                && NumericParser.TryParseWholeNumber(spec.Value.AsSpan(), out _)
                ? ColumnType.WholeNumber
                : ColumnType.FloatingPoint,
            ComparisonType.Timestamp => ColumnType.Timestamp,
            _ => throw new UnreachableException($"Unhandled ComparisonType: {spec.ComparisonType}"),
        };

        return Evaluate(rawValue, spec.Operator, spec.Value.AsSpan(), resolvedColumnType);
    }

    private static bool Evaluate(
        ReadOnlySpan<char> rawValue,
        FilterOperator op,
        ReadOnlySpan<char> specValue,
        ColumnType columnType)
    {
        if (IsStringOperator(op, columnType))
        {
            return EvaluateStringOperator(rawValue, specValue, op);
        }

        // Numeric/Timestamp comparison
        return columnType switch
        {
            ColumnType.WholeNumber => EvaluateNumericLong(rawValue, specValue, op),
            ColumnType.FloatingPoint => EvaluateNumericDouble(rawValue, specValue, op),
            ColumnType.Timestamp => EvaluateTimestamp(rawValue, specValue, op),
            // Text or other types: numeric/timestamp operators are not supported; exclude the row
            _ => false,
        };
    }

    private static bool IsStringOperator(FilterOperator op, ColumnType columnType) =>
        op is FilterOperator.Contains or FilterOperator.NotContains
            or FilterOperator.StartsWith or FilterOperator.EndsWith
        || (columnType is ColumnType.Text && op is FilterOperator.Equals or FilterOperator.NotEquals);

    private static bool EvaluateStringOperator(
        ReadOnlySpan<char> rawValue,
        ReadOnlySpan<char> specValue,
        FilterOperator op
    )
    {
        StringComparison ignoreCase = StringComparison.OrdinalIgnoreCase;
        return op switch
        {
            FilterOperator.Contains => rawValue.Contains(specValue, ignoreCase),
            FilterOperator.NotContains => !rawValue.Contains(specValue, ignoreCase),
            FilterOperator.StartsWith => rawValue.StartsWith(specValue, ignoreCase),
            FilterOperator.EndsWith => rawValue.EndsWith(specValue, ignoreCase),
            FilterOperator.Equals => rawValue.Equals(specValue, ignoreCase),
            FilterOperator.NotEquals => !rawValue.Equals(specValue, ignoreCase),
            // Non-string operators are handled by the numeric/timestamp path; defensive fallback.
            _ => false,
        };
    }

    private static bool EvaluateNumericLong(
        ReadOnlySpan<char> rawValue,
        ReadOnlySpan<char> specValue,
        FilterOperator op
    )
    {
        if (
            !NumericParser.TryParseWholeNumber(rawValue, out long lv)
            || !NumericParser.TryParseWholeNumber(specValue, out long ls)
        )
        {
            return false;
        }

        return Compare(lv, ls, op);
    }

    private static bool EvaluateNumericDouble(
        ReadOnlySpan<char> rawValue,
        ReadOnlySpan<char> specValue,
        FilterOperator op
    )
    {
        // NaN equals nothing, so without this check NotEquals alone would keep NaN rows.
        if (
            !NumericParser.TryParseFloatingPoint(rawValue, out double dv)
            || double.IsNaN(dv)
            || !NumericParser.TryParseFloatingPoint(specValue, out double ds)
        )
        {
            return false;
        }

        return Compare(dv, ds, op);
    }

    private static bool EvaluateTimestamp(
        ReadOnlySpan<char> rawValue,
        ReadOnlySpan<char> specValue,
        FilterOperator op
    )
    {
        if (
            !TimestampParser.TryParse(rawValue, out DateTimeOffset tv)
            || !TimestampParser.TryParse(specValue, out DateTimeOffset ts)
        )
        {
            return false;
        }

        return Compare(tv.UtcTicks, ts.UtcTicks, op);
    }

    private static bool Compare<T>(T left, T right, FilterOperator op)
        where T : struct, IComparisonOperators<T, T, bool> =>
        op switch
        {
            FilterOperator.GreaterThan => left > right,
            FilterOperator.LessThan => left < right,
            FilterOperator.GreaterThanOrEqual => left >= right,
            FilterOperator.LessThanOrEqual => left <= right,
            FilterOperator.Equals => left == right,
            FilterOperator.NotEquals => left != right,
            _ => false,
        };
}
