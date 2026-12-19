using Microsoft.Net.Http.Headers;
using OrderFlow.Api.Http;
using Xunit;

namespace OrderFlow.Api.IntegrationTests.Http;

public sealed class ETagHelperTests
{
    private static readonly byte[] RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];

    [Fact]
    public void Format_ReturnsStrongQuotedBase64ETag()
    {
        var etag = ETagHelper.Format(RowVersion);

        Assert.False(etag.IsWeak);
        Assert.Equal($"\"{Convert.ToBase64String(RowVersion)}\"", etag.Tag.ToString());
    }

    [Fact]
    public void TryMatchIfMatch_CurrentTag_ReturnsCurrentRowVersion()
    {
        var etag = ETagHelper.Format(RowVersion).ToString();

        var matched = ETagHelper.TryMatchIfMatch(etag, RowVersion, out var rowVersion);

        Assert.True(matched);
        Assert.Equal(RowVersion, rowVersion);
    }

    [Fact]
    public void TryMatchIfMatch_Wildcard_ReturnsCurrentRowVersion()
    {
        var matched = ETagHelper.TryMatchIfMatch("*", RowVersion, out var rowVersion);

        Assert.True(matched);
        Assert.Equal(RowVersion, rowVersion);
    }

    [Fact]
    public void TryMatchIfMatch_StaleTagBeforeCurrentTag_MatchesCurrent()
    {
        var stale = ETagHelper.Format([9, 9, 8, 7, 6, 5, 4, 3]).ToString();
        var current = ETagHelper.Format(RowVersion).ToString();

        Assert.True(ETagHelper.TryMatchIfMatch($"{stale}, {current}", RowVersion, out _));
    }

    [Fact]
    public void TryMatchIfMatch_WeakTag_DoesNotMatch()
    {
        var weak = new EntityTagHeaderValue(ETagHelper.Format(RowVersion).Tag, isWeak: true).ToString();

        Assert.False(ETagHelper.TryMatchIfMatch(weak, RowVersion, out _));
    }

    [Fact]
    public void TryMatchIfMatch_DifferentTag_DoesNotMatch()
    {
        var other = ETagHelper.Format([9, 9, 9, 9, 9, 9, 9, 9]).ToString();

        Assert.False(ETagHelper.TryMatchIfMatch(other, RowVersion, out _));
    }

    [Fact]
    public void TryMatchIfMatch_InvalidBase64_DoesNotMatch() =>
        Assert.False(ETagHelper.TryMatchIfMatch("\"not-base64\"", RowVersion, out _));

    [Fact]
    public void TryMatchIfMatch_MissingHeader_DoesNotMatch() =>
        Assert.False(ETagHelper.TryMatchIfMatch(null, RowVersion, out _));

    [Fact]
    public void MatchesIfNoneMatch_CurrentTag_ReturnsTrue()
    {
        var etag = ETagHelper.Format(RowVersion);

        Assert.True(ETagHelper.MatchesIfNoneMatch(etag.ToString(), etag));
    }

    [Fact]
    public void MatchesIfNoneMatch_WeakTag_ReturnsTrue()
    {
        var etag = ETagHelper.Format(RowVersion);
        var weak = new EntityTagHeaderValue(etag.Tag, isWeak: true).ToString();

        Assert.True(ETagHelper.MatchesIfNoneMatch(weak, etag));
    }

    [Fact]
    public void MatchesIfNoneMatch_Wildcard_ReturnsTrue()
    {
        var etag = ETagHelper.Format(RowVersion);

        Assert.True(ETagHelper.MatchesIfNoneMatch("*", etag));
    }

    [Fact]
    public void MatchesIfNoneMatch_OtherTag_ReturnsFalse()
    {
        var etag = ETagHelper.Format(RowVersion);
        var other = ETagHelper.Format([9, 9, 9, 9, 9, 9, 9, 9]).ToString();

        Assert.False(ETagHelper.MatchesIfNoneMatch(other, etag));
    }
}
