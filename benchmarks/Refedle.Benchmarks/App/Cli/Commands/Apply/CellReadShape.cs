namespace Refedle.Benchmarks.App.Cli.Commands.Apply;

/// <summary>Which columns of each record <see cref="ApplyCellReadBenchmarks"/> reads.</summary>
public enum CellReadShape
{
    /// <summary>All five input columns are output.</summary>
    AllOfFive,

    /// <summary>All fifty input columns are output.</summary>
    AllOfFifty,

    /// <summary>The first two of fifty input columns are output.</summary>
    FirstTwoOfFifty,

    /// <summary>The last two of fifty input columns are output.</summary>
    LastTwoOfFifty,
}
