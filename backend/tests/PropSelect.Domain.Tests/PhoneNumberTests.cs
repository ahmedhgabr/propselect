using PropSelect.Domain.Inquiries;

namespace PropSelect.Domain.Tests;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("01012345678", "+201012345678")]
    [InlineData("010 1234-5678", "+201012345678")]
    [InlineData("٠١٠١٢٣٤٥٦٧٨", "+201012345678")]
    [InlineData("+20 101 234 5678", "+201012345678")]
    [InlineData("00971501234567", "+971501234567")]
    public void Normalizes(string input, string expected)
    {
        Assert.True(PhoneNumber.TryNormalize(input, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("0101234567")]
    [InlineData("+20101234567")]
    [InlineData("call me")]
    [InlineData("+1234567890123456")]
    public void Rejects(string? input) => Assert.False(PhoneNumber.TryNormalize(input, out _));
}
