using Refedle.Engine.Models;

namespace Refedle.Engine;

/// <summary>
/// Represents a single output column, mapping a source column name to its (possibly renamed)
/// output name.
/// </summary>
/// <param name="SourceName">The original column name in the input file.</param>
/// <param name="OutputName">The column name to use in the output file.</param>
/// <param name="Transform">Optional cell-level transformation; <see langword="null"/> means pass-through.</param>
public sealed record BatchOutputColumn(string SourceName, string OutputName, CellTransformSpec? Transform = null);
