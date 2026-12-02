using Refedle.Engine.Models.Actions;

namespace Refedle.Engine.Filtering;

/// <summary>
/// A <see cref="FilterAction"/> resolved to its source column, shared by the
/// <see cref="IFilterRowIndexer"/> implementations and the CLI batch pipeline.
/// It carries the action's <see cref="ComparisonType"/> rather than a column type, so how a
/// value is compared does not depend on the schema scan or on preceding casts.
/// </summary>
public readonly record struct FilterSpec(
    int SourceColumnIndex,
    ComparisonType ComparisonType,
    FilterOperator Operator,
    string Value
);
