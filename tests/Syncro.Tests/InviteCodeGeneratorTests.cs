using Syncro.AspNetCore.Directory;
using Xunit;

namespace Syncro.Tests;

public class InviteCodeGeneratorTests
{
    [Fact]
    public void Generate_Returns8CharCode()
    {
        var code = InviteCodeGenerator.Generate();
        Assert.Equal(8, code.Length);
    }

    [Fact]
    public void Generate_OnlyUsesValidAlphabet()
    {
        const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        for (int i = 0; i < 100; i++)
        {
            var code = InviteCodeGenerator.Generate();
            Assert.All(code, c => Assert.Contains(c, Alphabet));
        }
    }

    [Fact]
    public void Generate_ProducesUniqueCodesGenerally()
    {
        var codes = Enumerable.Range(0, 100).Select(_ => InviteCodeGenerator.Generate()).ToHashSet();
        Assert.True(codes.Count > 50);
    }
}
