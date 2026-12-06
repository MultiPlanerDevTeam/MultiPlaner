using System.ComponentModel.DataAnnotations;

namespace MultiPlanerSharedModels.Contracts.Common;

public sealed class PageRequest
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;

    [Range(1, 100)] public int PageSize { get; init; } = 50;

    public bool TryGetOffset(out int offset)
    {
        var raw = (long)(Page - 1) * PageSize;
        if (raw > int.MaxValue)
        {
            offset = 0;
            return false;
        }

        offset = (int)raw;
        return true;
    }
}

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);