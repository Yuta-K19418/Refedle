using Refedle.App.Tui.UI.Views.JsonRangeTreeNodes;
using Refedle.App.Tui.UI.Views.JsonTreeNodes;
using Refedle.Engine.IO;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// Abstract base for range-based tree views (<see cref="JsonArrayTreeView"/>, <see cref="JsonLinesTreeView"/>).
/// Handles progressive node loading, batch node addition, and event subscription lifecycle.
/// </summary>
internal closed class RangeTreeViewBase : MorphTreeView
{
    private readonly Action<Action> _uiThreadInvoke;
    private readonly long _nodeGroupSize;
    private readonly Action<long, long> _progressHandler;
    private readonly Action _completedHandler;
    private long _addedSuperRangeNodeCount;
    private int _finalHandled;

    protected RangeTreeViewBase(
        IRowIndexer indexer,
        Action onTableModeToggle,
        Action<ITreeNode?> onSelectionChanged,
        Action<Action> uiThreadInvoke,
        long nodeGroupSize)
        : base(onTableModeToggle, onSelectionChanged)
    {
        Indexer = indexer;
        _uiThreadInvoke = uiThreadInvoke;
        _nodeGroupSize = nodeGroupSize;
        _progressHandler = (_, _) => AddNodesBatch(isFinal: false);
        _completedHandler = () => AddNodesBatch(isFinal: true);
        TreeBuilder = new DelegateTreeBuilder<ITreeNode>(
            // canExpand = branch/leaf (shows expand/collapse icon); IsExpanded = current expansion state (open/closed).
            canExpand: static node =>
                // Type-based check only — never access Children here.
                // RangeTreeNodeBase: always expandable by design as it contains ≥ 1 element.
                // JsonObjectTreeNode/JsonArrayTreeNode: accessing Children would trigger an
                // immediate JSON parse of the element, bypassing lazy loading.
                node is RangeTreeNodeBase or JsonObjectTreeNode or JsonArrayTreeNode,
            childGetter: static node =>
            {
                if (node is RangeTreeNodeBase r)
                {
                    r.EnsureChildrenLoaded();
                }

                return node.Children;
            }
        );
    }

    protected IRowIndexer Indexer { get; }

    internal void StartProgressiveLoading()
    {
        Indexer.ProgressChanged += _progressHandler;
        Indexer.BuildIndexCompleted += _completedHandler;

        if (Indexer.IsIndexingCompleted)
        {
            _completedHandler();
        }
    }

    internal void BuildInitialNodes(long totalRows)
    {
        if (totalRows <= 0)
        {
            return;
        }

        if (totalRows <= RangePartitionPolicy.RangeSize)
        {
            AddSmallFileNodes(totalRows);
            return;
        }

        long totalRangeNodes = (totalRows + _nodeGroupSize - 1) / _nodeGroupSize;
        AddObjects(CreateRangeNodes(0, totalRangeNodes, totalRows));
    }

    private void AddNodesBatch(bool isFinal)
    {
        long currentRows = Indexer.TotalRows;
        long totalSuperRangeNodes = currentRows / _nodeGroupSize;
        long from = totalSuperRangeNodes;

        if (Volatile.Read(ref _addedSuperRangeNodeCount) < totalSuperRangeNodes)
        {
            long added = Interlocked.Exchange(ref _addedSuperRangeNodeCount, totalSuperRangeNodes);
            from = Math.Min(added, totalSuperRangeNodes);
        }

        bool addsRemainder = isFinal
            && Interlocked.Exchange(ref _finalHandled, 1) == 0
            && currentRows % _nodeGroupSize > 0;
        long to = addsRemainder ? totalSuperRangeNodes + 1 : totalSuperRangeNodes;

        if (from == to)
        {
            return;
        }

        _uiThreadInvoke(() => AddObjects(CreateRangeNodes(from, to, currentRows)));
    }

    // Lazy, and may run after more rows are indexed: every bound comes from the arguments.
    private IEnumerable<ITreeNode> CreateRangeNodes(long from, long to, long totalRows)
    {
        for (long g = from; g < to; g++)
        {
            long startIndex = g * _nodeGroupSize;
            yield return CreateRangeNode(startIndex, Math.Min(_nodeGroupSize, totalRows - startIndex));
        }
    }

    protected abstract RangeTreeNodeBase CreateRangeNode(long startIndex, long count);

    protected abstract void AddSmallFileNodes(long totalRows);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Indexer.ProgressChanged -= _progressHandler;
            Indexer.BuildIndexCompleted -= _completedHandler;
        }

        base.Dispose(disposing);
    }
}
