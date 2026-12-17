// 0.3.0: sf-cut-check runs on .NET 10 and reads plugins with Mutagen 0.55.0 (through BuildKit 0.8.0). These fail if a
// project file or lock file drifts back to an older runtime or Mutagen.
using Mutagen.Bethesda.Starfield;
using Xunit;

public class RuntimeTests
{
    [Fact]
    public void RunsOnDotNet10() => Assert.Equal(10, Environment.Version.Major);

    [Fact]
    public void ReadsWithMutagen0_55()
    {
        var v = typeof(Weapon).Assembly.GetName().Version!;
        Assert.Equal((0, 55), (v.Major, v.Minor));
    }

    [Fact]
    public void ConditionWalkerStillFindsConditionLists()
    {
        // Conditions.cs finds condition lists by reflection over Mutagen's public record classes. If Mutagen renames or
        // hides them, this record type would stop being seen as one that can hold conditions.
        Assert.True(typeof(Mutagen.Bethesda.Starfield.IConditionGetter).Assembly == typeof(Weapon).Assembly);
        Assert.Contains(typeof(Quest).GetProperties(), p => p.Name == "DialogConditions");
    }
}
