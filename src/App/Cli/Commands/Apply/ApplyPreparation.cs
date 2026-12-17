using Refedle.Engine;
using Refedle.Engine.Models;
using Refedle.Engine.Types;

namespace Refedle.App.Cli.Commands.Apply;

/// <summary>
/// The resolved state of the apply pipeline before any transformation or write happens.
/// Shared by <see cref="Runner"/> and <see cref="DryRunner"/>.
/// </summary>
/// <param name="Recipe">The loaded recipe.</param>
/// <param name="InputFormat">The format detected for the input file.</param>
/// <param name="OutputFormat">
/// The format detected for the output file, or null when no output file was given (dry run without <c>--output</c>).
/// </param>
/// <param name="ColumnNames">The full, ordered input column names resolved for the recipe's scope.</param>
/// <param name="OutputSchema">The output plan built from the input columns and the recipe's actions.</param>
internal sealed record ApplyPreparation(
    Recipe Recipe,
    DataFormat InputFormat,
    DataFormat? OutputFormat,
    IReadOnlyList<string> ColumnNames,
    BatchOutputSchema OutputSchema);
