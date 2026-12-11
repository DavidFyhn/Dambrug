namespace Service;

/// <summary>Thrown when input breaks a business rule. Keys are field names, values are messages for the user.</summary>
public class ValidationException(IDictionary<string, string[]> errors)
    : Exception("One or more fields are invalid.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
}
