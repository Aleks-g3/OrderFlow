namespace OrderFlow.Domain.ValueObjects;

public sealed record Email
{
    private const int MaxLength = 320;
    private const int MaxLocalPartLength = 64;

    public string Value { get; }

    public Email(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Email cannot be empty.", nameof(value));

        var normalized = value.Trim().ToLowerInvariant();
        if (normalized.Length > MaxLength || normalized.Any(char.IsWhiteSpace))
            throw new ArgumentException("Invalid email format.", nameof(value));

        var atIndex = normalized.IndexOf('@');
        if (atIndex <= 0 || atIndex != normalized.LastIndexOf('@'))
            throw new ArgumentException("Invalid email format.", nameof(value));

        var localPart = normalized[..atIndex];
        var domainPart = normalized[(atIndex + 1)..];

        if (localPart.Length > MaxLocalPartLength ||
            localPart.StartsWith('.') ||
            localPart.EndsWith('.') ||
            localPart.Contains("..") ||
            !localPart.All(IsAllowedLocalChar))
        {
            throw new ArgumentException("Invalid email format.", nameof(value));
        }

        if (domainPart.Length == 0 || !domainPart.Contains('.'))
            throw new ArgumentException("Email domain must contain a dot.", nameof(value));

        foreach (var label in domainPart.Split('.'))
        {
            if (label.Length == 0 ||
                label.Length > 63 ||
                label.StartsWith('-') ||
                label.EndsWith('-') ||
                !label.All(IsAllowedDomainChar))
            {
                throw new ArgumentException("Invalid email format.", nameof(value));
            }
        }

        Value = normalized;
    }

    private static bool IsAllowedLocalChar(char c) =>
        char.IsLetterOrDigit(c) || c is '.' or '_' or '%' or '+' or '-';

    private static bool IsAllowedDomainChar(char c) =>
        char.IsLetterOrDigit(c) || c == '-';
}
