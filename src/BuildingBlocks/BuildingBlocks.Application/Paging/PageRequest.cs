namespace BuildingBlocks.Application.Paging;

public sealed record PageRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public int Skip => (Page - 1) * PageSize;

    public PageRequest Normalize() => new(
        Math.Max(Page, 1),
        PageSize < 1 ? DefaultPageSize : Math.Min(PageSize, MaxPageSize));
}
