namespace Gateway;

/// <summary>
/// Service-to-service endpoints live under <c>/internal</c> and must never be reachable from outside.
/// Any request with an <c>internal</c> path segment is answered with 404 before routing, whatever its
/// casing or how the slashes are written.
/// </summary>
public sealed class InternalPathGuard(RequestDelegate next)
{
    private const string InternalSegment = "internal";

    public Task InvokeAsync(HttpContext context)
    {
        if (IsInternal(context.Request.Path))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return next(context);
    }

    internal static bool IsInternal(PathString path) =>
        path.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => segment.Equals(InternalSegment, StringComparison.OrdinalIgnoreCase)) == true;
}
