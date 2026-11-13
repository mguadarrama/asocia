using System.Security.Cryptography;
using System.Text;
using Asocia.Core.Auth;

namespace Asocia.Tests.Auth;

public sealed class MagicLinkTokenFormatTests
{
    [Fact]
    public void Generate_IsBase64Url_43Chars()
    {
        var token = MagicLinkTokens.Generate();

        Assert.Equal(43, token.Length);
        Assert.Matches(@"\A[A-Za-z0-9\-_]{43}\z", token);
    }

    [Fact]
    public void Generate_IsRandom()
    {
        Assert.NotEqual(MagicLinkTokens.Generate(), MagicLinkTokens.Generate());
    }

    [Fact]
    public void Hash_IsLowerHex64_AndMatchesSha256()
    {
        var token = MagicLinkTokens.Generate();
        var hash = MagicLinkTokens.Hash(token);

        Assert.Equal(64, hash.Length);
        Assert.Matches(@"\A[0-9a-f]{64}\z", hash);
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        Assert.Equal(expected, hash);
    }
}
