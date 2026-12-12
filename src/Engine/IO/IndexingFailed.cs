namespace Refedle.Engine.IO;

/// <summary>
/// The build was stopped by an exception other than a cancellation.
/// </summary>
/// <param name="Reason">The exception that interrupted the build.</param>
public sealed record IndexingFailed(Exception Reason) : IndexingStatus;
