// 0.2.3: --types with a name that is no record type is refused, and the exit code and plurals of the small messages.
using SfCutCheck;
using Xunit;

public class TypeNamesTests
{
    [Fact]
    public void RealTypeNamesAreKnown_AnyCase()
    {
        var known = TypeNames.Known([])!;
        Assert.NotNull(known);
        Assert.Empty(TypeNames.Unknown(["Weapon", "armor", "Quest", "Cell"], known));
    }

    [Fact]
    public void BogusTypeIsUnknown_AndTheMessageNamesIt()
    {
        var known = TypeNames.Known([])!;
        var unknown = TypeNames.Unknown(["Weapon", "Bogus"], known);
        Assert.Equal(["Bogus"], unknown);
        var msg = TypeNames.Message(unknown);
        Assert.StartsWith("unknown record type for --types: Bogus.", msg);
        Assert.Contains("Weapon", msg);
        Assert.StartsWith("unknown record types for --types: Bogus, Nope.", TypeNames.Message(["Bogus", "Nope"]));
    }

    [Fact]
    public void ATypeTheRunReadIsKnownEvenIfMutagenDoesNotListIt()
    {
        var known = TypeNames.Known(["MadeUpTypeFromTheRun"])!;
        Assert.Empty(TypeNames.Unknown(["MadeUpTypeFromTheRun"], known));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(0, 3, 3)]
    [InlineData(1, 3, 1)]
    public void ExitCode_DeadIs1_UncheckedWithNoDeadIs3_CleanIs0(int dead, int cannot, int expected) =>
        Assert.Equal(expected, ResultText.ExitCode(dead, cannot));

    [Theory]
    [InlineData(1, "1 record")]
    [InlineData(2, "2 records")]
    [InlineData(1234, "1,234 records")]
    public void Plural(int n, string expected) => Assert.Equal(expected, ResultText.P(n, "record"));
}
