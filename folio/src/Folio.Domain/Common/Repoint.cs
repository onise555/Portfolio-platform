namespace Folio.Domain.Common;

/// <summary>
/// One id swapped for another inside a list, for merging two taxonomy entries.
///
/// <para>Order is kept and duplicates are dropped: a piece filed under "Unity" and "Unity3D"
/// that has the second merged into the first is filed under "Unity" once, where "Unity" already
/// stood. The first occurrence wins, so the list reads the way it did, one entry shorter.</para>
///
/// <para>The same list comes back when the id is not in it, so a caller can tell "nothing
/// changed" by reference and leave the row alone - a merge touches every holder it reads, and
/// writing back the ones it did not change would be a write per row for nothing.</para>
/// </summary>
public static class Repoint
{
    public static IReadOnlyList<T> Ids<T>(IReadOnlyList<T> ids, T from, T into) where T : struct, IEquatable<T>
    {
        if (!ids.Contains(from)) return ids;

        var result = new List<T>(ids.Count);
        foreach (var id in ids)
        {
            var next = id.Equals(from) ? into : id;
            if (!result.Contains(next)) result.Add(next);
        }

        return result;
    }

    public static T One<T>(T id, T from, T into) where T : struct, IEquatable<T> => id.Equals(from) ? into : id;
}
