namespace BuildingBlocks.Application.Exceptions;

/// <summary>The record was changed by someone else since it was read.</summary>
public sealed class ConcurrencyConflictException(Exception? innerException = null)
    : Exception("The record was modified by another request. Reload it and try again.", innerException);
