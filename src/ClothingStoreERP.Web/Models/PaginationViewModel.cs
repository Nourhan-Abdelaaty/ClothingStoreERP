using System.Globalization;

namespace ClothingStoreERP.Web.Models;

public sealed class PaginationViewModel
{
    public string Controller { get; init; } = string.Empty;
    public string Action { get; init; } = string.Empty;
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
    public IReadOnlyDictionary<string, string?> RouteValues { get; init; } =
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    public string? AriaLabel { get; init; }
    public string PageNumberParameterName { get; init; } = "PageNumber";
    public string PageSizeParameterName { get; init; } = "PageSize";
    public string? Fragment { get; init; }

    public int TotalPages =>
        PageSize > 0 && TotalCount > 0
            ? (int)Math.Ceiling((double)TotalCount / PageSize)
            : 0;

    public int EffectiveCurrentPage
    {
        get
        {
            if (TotalPages <= 0)
            {
                return 0;
            }

            if (PageNumber < 1)
            {
                return 1;
            }

            return PageNumber > TotalPages ? TotalPages : PageNumber;
        }
    }

    public bool HasPreviousPage => TotalPages > 0 && PageNumber > 1;
    public bool HasNextPage => TotalPages > 0 && PageNumber < TotalPages;

    public int PreviousPageNumber =>
        TotalPages <= 0
            ? 1
            : Math.Clamp(PageNumber - 1, 1, TotalPages);

    public int NextPageNumber =>
        TotalPages <= 0
            ? 1
            : Math.Clamp(PageNumber + 1, 1, TotalPages);

    public int StartItem
    {
        get
        {
            if (TotalCount <= 0 || PageSize <= 0)
            {
                return 0;
            }

            var start = ((long)Math.Max(PageNumber, 1) - 1L) * PageSize + 1L;
            return start > TotalCount ? TotalCount : (int)start;
        }
    }

    public int EndItem
    {
        get
        {
            if (TotalCount <= 0 || PageSize <= 0)
            {
                return 0;
            }

            var end = (long)Math.Max(PageNumber, 1) * PageSize;
            return end > TotalCount ? TotalCount : (int)end;
        }
    }

    public IReadOnlyList<int?> GetVisiblePageNumbers(int windowRadius = 2)
    {
        var totalPages = TotalPages;
        if (totalPages <= 0)
        {
            return [];
        }

        if (windowRadius < 0)
        {
            windowRadius = 0;
        }

        if (totalPages <= (windowRadius * 2) + 5)
        {
            var all = new List<int?>(totalPages);
            for (var p = 1; p <= totalPages; p++)
            {
                all.Add(p);
            }

            return all;
        }

        var current = EffectiveCurrentPage;
        var windowStart = Math.Max(2, current - windowRadius);
        var windowEnd = Math.Min(totalPages - 1, current + windowRadius);

        var items = new List<int?> { 1 };
        if (windowStart > 2)
        {
            items.Add(null);
        }

        for (var p = windowStart; p <= windowEnd; p++)
        {
            items.Add(p);
        }

        if (windowEnd < totalPages - 1)
        {
            items.Add(null);
        }

        items.Add(totalPages);
        return items;
    }

    public Dictionary<string, string?> BuildRouteValues(int targetPage)
    {
        var pageNumberParam = string.IsNullOrWhiteSpace(PageNumberParameterName) ? "PageNumber" : PageNumberParameterName;
        var pageSizeParam = string.IsNullOrWhiteSpace(PageSizeParameterName) ? "PageSize" : PageSizeParameterName;
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in RouteValues)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
            {
                continue;
            }

            if (string.Equals(pair.Key, pageNumberParam, StringComparison.OrdinalIgnoreCase)
                || string.Equals(pair.Key, pageSizeParam, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            result[pair.Key] = pair.Value;
        }

        var safePage = targetPage < 1 ? 1 : targetPage;
        result[pageNumberParam] = safePage.ToString(CultureInfo.InvariantCulture);
        if (PageSize > 0)
        {
            result[pageSizeParam] = PageSize.ToString(CultureInfo.InvariantCulture);
        }

        return result;
    }

    public static PaginationViewModel Create(
        string controller,
        string action,
        int pageNumber,
        int pageSize,
        int totalCount,
        IEnumerable<KeyValuePair<string, string?>>? routeValues = null,
        string? ariaLabel = null,
        string pageNumberParameterName = "PageNumber",
        string pageSizeParameterName = "PageSize",
        string? fragment = null)
    {
        var resolvedPageNumberParam = string.IsNullOrWhiteSpace(pageNumberParameterName) ? "PageNumber" : pageNumberParameterName.Trim();
        var resolvedPageSizeParam = string.IsNullOrWhiteSpace(pageSizeParameterName) ? "PageSize" : pageSizeParameterName.Trim();
        var resolvedFragment = string.IsNullOrWhiteSpace(fragment) ? null : fragment.Trim().TrimStart('#');

        var cleaned = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (routeValues is not null)
        {
            foreach (var pair in routeValues)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
                {
                    continue;
                }

                if (string.Equals(pair.Key, resolvedPageNumberParam, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(pair.Key, resolvedPageSizeParam, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                cleaned[pair.Key] = pair.Value;
            }
        }

        return new PaginationViewModel
        {
            Controller = controller,
            Action = action,
            PageNumber = pageNumber < 1 ? 1 : pageNumber,
            PageSize = pageSize,
            TotalCount = Math.Max(totalCount, 0),
            RouteValues = cleaned,
            AriaLabel = ariaLabel,
            PageNumberParameterName = resolvedPageNumberParam,
            PageSizeParameterName = resolvedPageSizeParam,
            Fragment = resolvedFragment
        };
    }

    public static string? FormatDate(DateOnly? date) =>
        date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
