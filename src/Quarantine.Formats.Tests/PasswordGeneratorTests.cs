using System.Linq;
using Quarantine.Formats;
using Xunit;

public class PasswordGeneratorTests
{
    [Fact]
    public void Generate_IsDeterministicDistinctAndTypeable()
    {
        var a = PasswordGenerator.Generate(1234);
        Assert.Equal(a, PasswordGenerator.Generate(1234));
        Assert.Equal(Campaign.Districts, a.Length);
        Assert.Equal(a.Length, a.Distinct().Count());
        foreach (var p in a)
        {
            Assert.InRange(p.Length, 4, PasswordGenerator.MaxLength);
            Assert.Equal(p.ToUpperInvariant(), p);
            Assert.True(p.All(c => (c >= 'A' && c <= 'Z') || c == ' '), p);
        }
        Assert.NotEqual(a, PasswordGenerator.Generate(99));
    }

    [Fact]
    public void SwapInto_ReplacesTheQuotedPasswordOnly()
    {
        const string text = "WELL DONE! PROCEED TO THE EXIT BAY WITH THIS PASSWORD: 'OLD WORDS HERE'\", \"BYE";
        Assert.Equal("WELL DONE! PROCEED TO THE EXIT BAY WITH THIS PASSWORD: 'NEW ONE'\", \"BYE", PasswordGenerator.SwapInto(text, "NEW ONE"));
        Assert.Equal("NO CODE HERE 'X'", PasswordGenerator.SwapInto("NO CODE HERE 'X'", "NEW"));
    }
}
