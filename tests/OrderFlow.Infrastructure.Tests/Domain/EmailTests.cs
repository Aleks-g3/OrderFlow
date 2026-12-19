using OrderFlow.Domain.ValueObjects;
using Xunit;

namespace OrderFlow.Infrastructure.Tests.Domain;

public sealed class EmailTests
{
    [Theory]
    [InlineData("Klient@Firma.PL", "klient@firma.pl")]
    [InlineData("  USER@example.com  ", "user@example.com")]
    [InlineData("jan.kowalski+tag@sub.domena.org", "jan.kowalski+tag@sub.domena.org")]
    public void Constructor_ValidEmail_NormalizesToTrimmedLowercase(string input, string expected)
    {
        var email = new Email(input);
        Assert.Equal(expected, email.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("niepoprawny-email")]
    [InlineData("@firma.pl")]
    [InlineData("klient@")]
    [InlineData("klient@localhost")]
    [InlineData("a b@firma.pl")]
    [InlineData("a@@firma.pl")]
    [InlineData("a..b@firma.pl")]
    [InlineData(".a@firma.pl")]
    [InlineData("a.@firma.pl")]
    [InlineData("a@firma..pl")]
    [InlineData("a@-firma.pl")]
    [InlineData("a@firma-.pl")]
    public void Constructor_InvalidEmail_ThrowsArgumentException(string invalid) =>
        Assert.Throws<ArgumentException>(() => new Email(invalid));

    [Fact]
    public void Constructor_LocalPartTooLong_ThrowsArgumentException()
    {
        var invalid = new string('a', 65) + "@firma.pl";
        Assert.Throws<ArgumentException>(() => new Email(invalid));
    }
}