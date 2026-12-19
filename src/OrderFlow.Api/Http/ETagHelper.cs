using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace OrderFlow.Api.Http;

public static class ETagHelper
{
    public static EntityTagHeaderValue Format(byte[] rowVersion)
    {
        var base64 = Convert.ToBase64String(rowVersion);
        return new EntityTagHeaderValue($"\"{base64}\"", isWeak: false);
    }

    public static bool MatchesIfNoneMatch(string? ifNoneMatchHeader, EntityTagHeaderValue currentETag)
    {
        if (string.IsNullOrWhiteSpace(ifNoneMatchHeader))
            return false;

        if (ifNoneMatchHeader.Trim() == "*")
            return true;

        if (!EntityTagHeaderValue.TryParseList(ifNoneMatchHeader.Split(','), out var tags) || tags.Count == 0)
            return false;

        var current = Normalize(currentETag.Tag);
        return current is not null &&
            tags.Any(tag => string.Equals(Normalize(tag.Tag), current, StringComparison.Ordinal));
    }

    public static bool TryMatchIfMatch(string? ifMatchHeader, byte[] currentRowVersion, out byte[] matchedRowVersion)
    {
        matchedRowVersion = [];

        if (string.IsNullOrWhiteSpace(ifMatchHeader))
            return false;

        if (ifMatchHeader.Trim() == "*")
        {
            matchedRowVersion = currentRowVersion;
            return true;
        }

        if (!EntityTagHeaderValue.TryParseList(ifMatchHeader.Split(','), out var tags) || tags.Count == 0)
            return false;

        foreach (var tag in tags)
        {
            if (tag.IsWeak || !TryDecode(tag.Tag, out var candidate))
                continue;

            if (candidate.AsSpan().SequenceEqual(currentRowVersion))
            {
                matchedRowVersion = currentRowVersion;
                return true;
            }
        }

        return false;
    }

    private static string? Normalize(StringSegment tag) => tag.Value?.Trim('"');

    private static bool TryDecode(StringSegment tag, out byte[] rowVersion)
    {
        rowVersion = [];
        var raw = Normalize(tag);
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        try
        {
            rowVersion = Convert.FromBase64String(raw);
            return rowVersion.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
