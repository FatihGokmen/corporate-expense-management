namespace BuildingBlocks.Application.Paging;

public sealed record PageRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Highest page whose offset still fits in an int, so <see cref="Skip"/> can never overflow.</summary>
    public const int MaxPage = int.MaxValue / MaxPageSize;

    public int Skip => (Page - 1) * PageSize;

    public PageRequest Normalize() => new(
        Math.Clamp(Page, 1, MaxPage),
        PageSize < 1 ? DefaultPageSize : Math.Min(PageSize, MaxPageSize));
}
