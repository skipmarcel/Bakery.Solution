namespace Bakery.Core;

/// <summary>
/// Small helper for guard clauses: checks that fail fast with a clear message
/// instead of letting bad data travel deeper into the system.
/// </summary>
public static class Guard
{
    public static string NotBlank(string? value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{paramName} is required.", paramName);
        return value.Trim();
    }

    public static decimal NotNegative(decimal value, string paramName)
    {
        if (value < 0)
            throw new ArgumentOutOfRangeException(paramName, value, $"{paramName} cannot be negative.");
        return value;
    }

    public static int Positive(int value, string paramName)
    {
        if (value <= 0)
            throw new ArgumentOutOfRangeException(paramName, value, $"{paramName} must be greater than zero.");
        return value;
    }
}
