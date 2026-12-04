namespace BuildingBlocks.Application.Exceptions;

/// <summary>
/// The resource does not exist or is not visible to the caller. Both cases intentionally look the same.
/// </summary>
public sealed class NotFoundException(string resource, object key)
    : Exception($"{resource} '{key}' was not found.")
{
    public string Resource { get; } = resource;
}
