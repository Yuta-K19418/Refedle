using AwesomeAssertions;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;

namespace Refedle.Tests.App.Tui.UI;

public sealed class FilterScanSessionTests
{
    private sealed class Fixture : IDisposable
    {
        private int _progressCalls;

        public Fixture()
        {
            StringRowsFakeTableSource source = new(
                [["[0]", "A"], ["[1]", "B"]],
                ["#", "name"]);
            TableSchema schema = new()
            {
                Columns = [new ColumnSchema { Name = "name", Type = ColumnType.Text, ColumnIndex = 0 }],
                SourceFormat = DataFormat.JsonArray,
            };
            IReadOnlyList<IMorphAction> actions =
                [FilterAction.Create("name", FilterOperator.Equals, ComparisonType.Text, "B").Value];
            Transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);
            Indexer = Transformer.FilterRowIndexer.Should().BeOfType<FocusedTableFilterRowIndexer>().Subject;
            Action<int, int> handler = (_, _) => Interlocked.Increment(ref _progressCalls);
            Indexer.ProgressChanged += handler;
            Cts = new CancellationTokenSource();
            TableView = new FocusedTableView();
            Session = new FilterScanSession(Cts, Indexer, TableView, handler);
        }

        public FocusedTableView TableView { get; }
        public FilterScanSession Session { get; }
        public FocusedTableTransformer Transformer { get; }
        public FocusedTableFilterRowIndexer Indexer { get; }
        public CancellationTokenSource Cts { get; }
        public int ProgressCalls => Volatile.Read(ref _progressCalls);

        public void Dispose()
        {
            Session.Dispose();
            TableView.Dispose();
            Transformer.Dispose();
        }
    }

    [Fact]
    public async Task Dispose_Once_UnsubscribesProgressAndDisposesCts()
    {
        // Arrange
        using Fixture fixture = new();

        // Act
        fixture.Session.Dispose();
        await fixture.Indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        fixture.ProgressCalls.Should().Be(0);
        Func<CancellationToken> readCtsToken = () => fixture.Cts.Token;
        readCtsToken.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        // Arrange
        using Fixture fixture = new();
        fixture.Session.Dispose();

        // Act
        Action disposeAgain = () => fixture.Session.Dispose();

        // Assert
        disposeAgain.Should().NotThrow();
    }
}
