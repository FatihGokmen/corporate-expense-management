namespace Identity.Application.Users;

public sealed record UserListQuery(string? Search = null, string? Role = null, int Page = 1, int PageSize = 20);
