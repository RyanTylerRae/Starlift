#nullable enable

using System.Collections.Generic;

/// <summary>
/// Global list of live objects of one type, across every loaded scene. Components add themselves in
/// OnEnable and remove themselves in OnDisable, so a level that unloads drops out on its own - use this
/// instead of caching FindObjectsByType results, which go stale once levels stream in and out.
/// </summary>
public static class Registry<T> where T : UnityEngine.Object
{
    private static readonly List<T> items = new();

    public static IReadOnlyList<T> All
    {
        get
        {
            return items;
        }
    }

    public static void Register(T item)
    {
        if (items.Contains(item))
        {
            return;
        }

        items.Add(item);
    }

    public static void Unregister(T item)
    {
        items.Remove(item);
    }
}
