using BuildingBlocks.Application.Paging;

namespace BuildingBlocks.Tests.Application;

public class PagingTests
{
    [Fact]
    public void Huge_page_number_does_not_overflow_skip()
    {
        var page = new PageRequest(int.MaxValue, PageRequest.MaxPageSize).Normalize();

        Assert.True(page.Skip >= 0);
    }

    [Fact]
    public void Page_below_one_becomes_first_page()
    {
        Assert.Equal(1, new PageRequest(0, 10).Normalize().Page);
    }

    [Fact]
    public void Page_size_is_limited()
    {
        Assert.Equal(PageRequest.MaxPageSize, new PageRequest(1, 1000).Normalize().PageSize);
    }
}
