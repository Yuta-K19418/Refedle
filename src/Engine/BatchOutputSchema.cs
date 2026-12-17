using Refedle.Engine.Filtering;

namespace Refedle.Engine;

/// <summary>
/// Immutable, format-agnostic output plan produced by <see cref="ActionApplier"/>.
/// Describes which columns to project and which filter conditions to evaluate per row.
/// </summary>
/// <param name="Columns">
/// The ordered list of columns to include in the output.
/// Each entry carries the source column name and the (possibly renamed) output name.
/// </param>
/// <param name="Filters">
/// The resolved filter specifications to evaluate per row.
/// Rows that fail any spec are excluded (AND semantics).
/// </param>
public sealed record BatchOutputSchema(
    IReadOnlyList<BatchOutputColumn> Columns,
    IReadOnlyList<FilterSpec> Filters);
