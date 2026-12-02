using System.Diagnostics;
using System.Globalization;
using Refedle.Engine.IO.Csv;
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
    /// String operators compare the text as written, ignoring case. Other operators parse
    /// <paramref name="rawValue"/> and <see cref="FilterSpec.Value"/> as directed by
    /// <see cref="FilterSpec.ComparisonType"/>; on parse failure the row is excluded, and
    /// they always return <see langword="false"/> for <see cref="ComparisonType.Text"/>.
    /// Numeric comparison resolves per row to <see cref="ColumnType.WholeNumber"/> only when
    /// both the row value and the threshold parse as whole numbers; otherwise it falls back to
    /// <see cref="ColumnType.FloatingPoint"/> so a mixed integer/decimal pair still compares.
    /// </summary>
    public static bool EvaluateFilter(ReadOnlySpan<char> rawValue, FilterSpec spec)
    {
        ColumnType resolvedColumnType = spec.ComparisonType switch
        {
            ComparisonType.Text => ColumnType.Text,
            // WholeNumber only when both sides are integers; otherwise a decimal threshold
            // (e.g. "40.5") would fail long parsing and wrongly exclude an integer row.
            ComparisonType.Number => TypeInferrer.TryParseWholeNumber(rawValue, out _)
                && TypeInferrer.TryParseWholeNumber(spec.Value.AsSpan(), out _)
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
        if (IsStringOperator(op))
        {
            return EvaluateStringOperator(rawValue, specValue, op);
        }

        // Numeric/Timestamp comparison operators
        return columnType switch
        {
            ColumnType.WholeNumber => EvaluateNumericLong(rawValue, specValue, op),
            ColumnType.FloatingPoint => EvaluateNumericDouble(rawValue, specValue, op),
            ColumnType.Timestamp => EvaluateTimestamp(rawValue, specValue, op),
            // Text or other types: numeric/timestamp operators are not supported; exclude the row
            _ => false,
        };
    }

    private static bool IsStringOperator(FilterOperator op) =>
        op is FilterOperator.Contains or FilterOperator.NotContains
            or FilterOperator.StartsWith or FilterOperator.EndsWith
            or FilterOperator.Equals or FilterOperator.NotEquals;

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
            !long.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lv)
            || !long.TryParse(specValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ls)
        )
        {
            return false;
        }

        return op switch
        {
            FilterOperator.GreaterThan => lv > ls,
            FilterOperator.LessThan => lv < ls,
            FilterOperator.GreaterThanOrEqual => lv >= ls,
            FilterOperator.LessThanOrEqual => lv <= ls,
            _ => false,
        };
    }

    private static bool EvaluateNumericDouble(
        ReadOnlySpan<char> rawValue,
        ReadOnlySpan<char> specValue,
        FilterOperator op
    )
    {
        if (
            !double.TryParse(
                rawValue,
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out double dv
            )
            || !double.TryParse(
                specValue,
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out double ds
            )
        )
        {
            return false;
        }

        return op switch
        {
            FilterOperator.GreaterThan => dv > ds,
            FilterOperator.LessThan => dv < ds,
            FilterOperator.GreaterThanOrEqual => dv >= ds,
            FilterOperator.LessThanOrEqual => dv <= ds,
            _ => false,
        };
    }

    private static bool EvaluateTimestamp(
        ReadOnlySpan<char> rawValue,
        ReadOnlySpan<char> specValue,
        FilterOperator op
    )
    {
        if (
            !DateTime.TryParse(rawValue, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime tv)
            || !DateTime.TryParse(specValue, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime ts)
        )
        {
            return false;
        }

        return op switch
        {
            FilterOperator.GreaterThan => tv > ts,
            FilterOperator.LessThan => tv < ts,
            FilterOperator.GreaterThanOrEqual => tv >= ts,
            FilterOperator.LessThanOrEqual => tv <= ts,
            _ => false,
        };
    }
}
