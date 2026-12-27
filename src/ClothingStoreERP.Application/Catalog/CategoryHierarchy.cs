namespace ClothingStoreERP.Application.Catalog;

public sealed record CategoryHierarchyNode(Guid Id, string Name, Guid? ParentId);

public static class CategoryHierarchy
{
    public const string PathSeparator = " › ";

    public static IReadOnlyDictionary<Guid, string> BuildPathLookup(IEnumerable<CategoryHierarchyNode> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        var nodesById = categories.ToDictionary(node => node.Id);
        var cache = new Dictionary<Guid, string>(nodesById.Count);

        foreach (var node in nodesById.Values)
        {
            ResolvePath(node.Id, nodesById, cache);
        }

        return cache;
    }

    public static HashSet<Guid> ExpandWithDescendants(
        IEnumerable<CategoryHierarchyNode> categories,
        IEnumerable<Guid> rootCategoryIds)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(rootCategoryIds);

        var childrenByParent = categories
            .Where(node => node.ParentId.HasValue)
            .ToLookup(node => node.ParentId!.Value, node => node.Id);

        var expanded = new HashSet<Guid>();
        var queue = new Queue<Guid>();

        foreach (var rootId in rootCategoryIds)
        {
            if (rootId != Guid.Empty && expanded.Add(rootId))
            {
                queue.Enqueue(rootId);
            }
        }

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            foreach (var childId in childrenByParent[currentId])
            {
                if (expanded.Add(childId))
                {
                    queue.Enqueue(childId);
                }
            }
        }

        return expanded;
    }

    public static IReadOnlyList<T> OrderHierarchically<T>(
        IEnumerable<T> items,
        Func<T, Guid> idSelector,
        Func<T, string> nameSelector,
        Func<T, Guid?> parentIdSelector)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(idSelector);
        ArgumentNullException.ThrowIfNull(nameSelector);
        ArgumentNullException.ThrowIfNull(parentIdSelector);

        var list = items.ToList();
        var byParent = list.ToLookup(parentIdSelector);
        var knownIds = list.Select(idSelector).ToHashSet();
        var visited = new HashSet<Guid>();
        var ordered = new List<T>(list.Count);

        void Visit(T item)
        {
            var id = idSelector(item);
            if (!visited.Add(id))
            {
                return;
            }

            ordered.Add(item);

            var children = byParent[id]
                .OrderBy(nameSelector, StringComparer.CurrentCultureIgnoreCase);
            foreach (var child in children)
            {
                Visit(child);
            }
        }

        var roots = list
            .Where(item => !parentIdSelector(item).HasValue || !knownIds.Contains(parentIdSelector(item)!.Value))
            .OrderBy(nameSelector, StringComparer.CurrentCultureIgnoreCase);

        foreach (var root in roots)
        {
            Visit(root);
        }

        foreach (var remaining in list.Where(item => !visited.Contains(idSelector(item))))
        {
            Visit(remaining);
        }

        return ordered;
    }

    public static IReadOnlyList<CatalogCategoryResult> WithPathsAndHierarchy(
        IEnumerable<CatalogCategoryResult> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        var list = categories.ToList();
        var nodes = list.Select(c => new CategoryHierarchyNode(c.Id, c.Name, c.ParentCategoryId)).ToList();
        var paths = BuildPathLookup(nodes);
        var ordered = OrderHierarchically(list, c => c.Id, c => c.Name, c => c.ParentCategoryId);

        return ordered
            .Select(c => c with { FullPath = paths.GetValueOrDefault(c.Id, c.Name) })
            .ToList();
    }

    private static string ResolvePath(
        Guid categoryId,
        IReadOnlyDictionary<Guid, CategoryHierarchyNode> nodesById,
        Dictionary<Guid, string> cache)
    {
        if (cache.TryGetValue(categoryId, out var cached))
        {
            return cached;
        }

        var segments = new Stack<string>();
        var visited = new HashSet<Guid>();
        var currentId = (Guid?)categoryId;

        while (currentId.HasValue
            && nodesById.TryGetValue(currentId.Value, out var node)
            && visited.Add(currentId.Value))
        {
            segments.Push(node.Name);
            currentId = node.ParentId;
        }

        var path = string.Join(PathSeparator, segments);
        cache[categoryId] = path;
        return path;
    }
}
