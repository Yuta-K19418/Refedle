namespace Refedle.App.Cli.Parsing;

// Allowed exception: the private nested ArgumentsParseResult lives in its own file.
// Suppressed per line: a GlobalSuppressions entry for the type would also hide its other MA0240 diagnostics.
#pragma warning disable MA0240
internal static partial class ArgumentParser
#pragma warning restore MA0240
{
    private sealed class ArgumentsParseResult
    {
        public string? InputFile { get; set; }
        public string? RecipeFile { get; set; }
        public string? OutputFile { get; set; }
        public bool IsDryRun { get; set; }
        public bool IsStrict { get; set; }
    }
}
