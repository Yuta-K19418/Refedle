namespace Refedle.Tests.App.Cli.IO;

/// <summary>A <see cref="MemoryStream"/> that counts how often it is disposed.</summary>
internal sealed class DisposeCountingStream : MemoryStream
{
    public int DisposeCount { get; private set; }

    protected override void Dispose(bool disposing)
    {
        DisposeCount++;
        base.Dispose(disposing);
    }
}
