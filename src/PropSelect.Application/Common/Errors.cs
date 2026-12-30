namespace PropSelect.Application.Common;

/// <summary>The record does not exist, or is not visible to this workspace.</summary>
public sealed class NotFoundException() : Exception("Not found.");

public sealed class ForbiddenException() : Exception("Not allowed.");

/// <summary>The request is valid but clashes with current data. The code is translated by the page.</summary>
public sealed class ConflictException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed class InvalidInputException(IDictionary<string, string[]> errors) : Exception("Invalid input.")
{
    public InvalidInputException(string field, string code) : this(new Dictionary<string, string[]> { [field] = [code] }) { }

    public IDictionary<string, string[]> Errors { get; } = errors;
}
