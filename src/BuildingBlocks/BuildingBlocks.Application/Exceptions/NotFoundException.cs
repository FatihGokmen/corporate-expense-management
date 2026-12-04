namespace BuildingBlocks.Application.Exceptions;

/// <summary>
/// The resource does not exist or is not visible to the caller. Both cases intentionally look the same.
/// </summary>
public sealed class NotFoundException(string resource, Guid id)
    : Exception($"{resource} '{id}' was not found.")
{
    public string Resource { get; } = resource;

    public Guid Id { get; } = id;
}
