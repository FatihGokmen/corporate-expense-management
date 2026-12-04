namespace BuildingBlocks.Domain;

/// <summary>
/// Thrown when a business rule is violated. <see cref="Code"/> is a stable, machine readable identifier.
/// </summary>
public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
