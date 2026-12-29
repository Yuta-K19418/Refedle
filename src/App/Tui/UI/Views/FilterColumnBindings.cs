using Refedle.Engine.Models;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// Resolves filter column names against a schema that may not have every column yet, by following,
/// action by action, which source property each name refers to. It is independent of the displayed
/// columns: a name stands for the property of the same name until an action renames or deletes it.
/// </summary>
internal sealed class FilterColumnBindings
{
    // A null value marks a name that no longer refers to any column.
    private readonly Dictionary<string, string?> _properties = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, int> _schemaIndices;
    private readonly List<string> _unknownColumns = [];

    /// <summary>
    /// Initializes a new instance of <see cref="FilterColumnBindings"/>.
    /// </summary>
    /// <param name="schema">The schema of the source before any actions are applied.</param>
    internal FilterColumnBindings(TableSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        _schemaIndices = schema.Columns.ToDictionary(static c => c.Name, static c => c.ColumnIndex, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets the resolved properties that the schema does not have. Their source column indices
    /// follow the schema columns, in this order.
    /// </summary>
    internal IReadOnlyList<string> UnknownColumns => _unknownColumns;

    /// <summary>
    /// Returns the source column index for <paramref name="name"/>, or <see langword="null"/> when
    /// the name refers to no column at this point in the stack.
    /// </summary>
    internal int? ResolveSourceIndex(string name)
    {
        if (ResolveProperty(name) is not { } property)
        {
            return null;
        }

        if (_schemaIndices.TryGetValue(property, out int schemaIndex))
        {
            return schemaIndex;
        }

        int unknownIndex = _unknownColumns.IndexOf(property);
        if (unknownIndex < 0)
        {
            unknownIndex = _unknownColumns.Count;
            _unknownColumns.Add(property);
        }

        return _schemaIndices.Count + unknownIndex;
    }

    /// <summary>
    /// Moves the property of <paramref name="oldName"/> to <paramref name="newName"/>, replacing
    /// whatever the new name referred to. Does nothing when the old name refers to no column.
    /// </summary>
    internal void Rename(string oldName, string newName)
    {
        if (ResolveProperty(oldName) is not { } property)
        {
            return;
        }

        Remove(oldName);
        _properties[newName] = property;
    }

    /// <summary>Makes <paramref name="name"/> refer to no column until a rename assigns one to it.</summary>
    internal void Remove(string name) => _properties[name] = null;

    private string? ResolveProperty(string name) =>
        _properties.TryGetValue(name, out string? property) ? property : name;
}
