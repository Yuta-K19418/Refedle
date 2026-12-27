namespace Refedle.Tests.App.Cli.IO;

/// <summary>
/// A <see cref="MemoryStream"/> whose first disposal throws <see cref="IOException"/> and whose
/// later disposals succeed. Counts every attempt.
/// </summary>
internal sealed class FailingFirstDisposeStream : MemoryStream
{
    public int DisposeCount { get; private set; }

    protected override void Dispose(bool disposing)
    {
        DisposeCount++;
        if (DisposeCount == 1)
        {
            throw new IOException("The first disposal fails.");
        }

        base.Dispose(disposing);
    }
}
