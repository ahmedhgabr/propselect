namespace PropSelect.Domain.Common;

/// <summary>Raised when a value would break a business rule.</summary>
public sealed class DomainException(string message) : Exception(message);
