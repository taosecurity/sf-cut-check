// 0.2.1 (Round 3): C2 the RESULT line names what it leaves out, C5 find --word with a multi-word query.
using SfCutCheck;
using Xunit;

public class ResultTextTests
{
    [Fact]
    public void LeftOutStructureRecordsAreNamed_NotReachesAll()
    {
        // 45 records, 37 of them unlinked structure records the default types leave out; the 8 content records are reached.
        var s = ResultText.Build("MyMod.esm", 45, 0, 37, 37, 0, 0, typesGiven: false);
        Assert.DoesNotContain("reaches all of them", s);
        Assert.Contains("all of its content records", s);
        Assert.Contains("leaves out 37 structure records that nothing in the game reaches", s);
        Assert.Contains("--all-types", s);
    }

    [Fact]
    public void NothingLeftOut_KeepsTheOldSentence()
    {
        var s = ResultText.Build("MyMod.esm", 3, 0, 0, 0, 1, 0, typesGiven: false);
        Assert.StartsWith("RESULT: MyMod.esm adds 3 records, and the game reaches all of them. 1 is reached only through", s);
        Assert.DoesNotContain("leaves out", s);
    }

    [Fact]
    public void DeadRecords_StillCountedAndLeftOutStillNamed()
    {
        var s = ResultText.Build("MyMod.esm", 90, 7, 70, 70, 0, 0, typesGiven: false);
        Assert.Contains("nothing in the game reaches 7 of them", s);
        Assert.Contains("leaves out 70 structure records", s);
    }

    [Fact]
    public void WithTypes_SaysTheTypesAreTheReason()
    {
        var s = ResultText.Build("MyMod.esm", 10, 0, 1, 1, 0, 0, typesGiven: true);
        Assert.Contains("records of the types you chose", s);
        Assert.Contains("leaves out 1 record that nothing in the game reaches, because its type isn't in --types", s);
    }

    // Code review round 2 (2026-11-27): the counts come from ForPlugin, which is tested here, not from Program.cs.
    static Dictionary<Verdict, int> Counts(params (Verdict V, int N)[] c) => c.ToDictionary(x => x.V, x => x.N);

    [Fact]
    public void ForPlugin_LeftOutDevOnlyStructure_NotReachesAll()
    {
        // 13 records: 8 content records Reached, 5 structure records reached only from test cells (left out by default).
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Reached, 8), (Verdict.DevOnly, 5)), [], typesGiven: false);
        Assert.Equal((0, 0, 5), (r.Dead, r.LeftOutDead, r.LeftOut));
        Assert.DoesNotContain("reaches all of them", r.Text);
        Assert.Contains("all of its content records", r.Text);
    }

    [Fact]
    public void ForPlugin_CountsReportedAndLeftOutDead()
    {
        // 20 records: 10 Reached; reported 2 Orphaned, 1 Unreferenced, 1 Maybe; left out 4 Orphaned, 2 DevOnly.
        var counts = Counts((Verdict.Reached, 10), (Verdict.Orphaned, 6), (Verdict.Unreferenced, 1), (Verdict.Maybe, 1), (Verdict.DevOnly, 2));
        Verdict[] reported = [Verdict.Orphaned, Verdict.Orphaned, Verdict.Unreferenced, Verdict.Maybe];
        var r = ResultText.ForPlugin("MyMod.esm", counts, reported, typesGiven: false);
        Assert.Equal((3, 4, 6), (r.Dead, r.LeftOutDead, r.LeftOut));
        Assert.Contains("adds 20 records, and nothing in the game reaches 3 of them", r.Text);
        Assert.Contains("leaves out 4 structure records", r.Text);
    }

    [Fact]
    public void ForPlugin_NothingLeftOut_ReachesAll()
    {
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Reached, 4), (Verdict.Maybe, 1)), [Verdict.Maybe], typesGiven: false);
        Assert.Equal((0, 0, 0), (r.Dead, r.LeftOutDead, r.LeftOut));
        Assert.Contains("the game reaches all of them. 1 is reached only through", r.Text);
    }

    // 0.2.2 (PMTWeek-2026-12-10): RESULT wording, rows 10, 11, 17 and 18 of the triage.
    [Fact]
    public void OneDeadRecord_SaysItNotThem()
    {
        var s = ResultText.Build("MyMod.esm", 5, 1, 0, 0, 0, 0, typesGiven: false);
        Assert.Contains("reaches 1 of them. The reports list it as Orphaned or Unreferenced.", s);
        Assert.DoesNotContain("list them", s);
    }

    [Fact]
    public void OverridesOnlyPlugin_HasNothingToCheck()
    {
        var r = ResultText.ForPlugin("MyMod.esm", Counts(), [], typesGiven: false);
        Assert.Contains("adds no records of its own", r.Text);
        Assert.DoesNotContain("reaches all of them", r.Text);
        Assert.Equal(0, r.Dead);
    }

    [Fact]
    public void CannotCheckRows_AreNamed_AndNotReachedAll()
    {
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Reached, 4), (Verdict.CannotCheck, 2)),
            [Verdict.CannotCheck, Verdict.CannotCheck], typesGiven: false);
        Assert.Equal(0, r.Dead);
        Assert.Contains("all of them, except the ones that could not be checked", r.Text);
        Assert.Contains("2 records could not be checked", r.Text);
        Assert.Contains("CannotCheck", r.Text);
    }

    [Fact]
    public void CannotCheckRows_AreNamedAlongsideDeadRecords()
    {
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Orphaned, 1), (Verdict.CannotCheck, 1)),
            [Verdict.Orphaned, Verdict.CannotCheck], typesGiven: false);
        Assert.Contains("1 record could not be checked", r.Text);
    }

    [Fact]
    public void CannotCheck_OfALeftOutType_IsCountedAndNamed()
    {
        // 2 CannotCheck records, none of them reported (their type is left out of the run): still counted, exit 3.
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Reached, 4), (Verdict.CannotCheck, 2)), [], typesGiven: false);
        Assert.Equal(2, r.CannotCheck);
        Assert.Equal(3, ResultText.ExitCode(r.Dead, r.CannotCheck));
        Assert.Contains("2 records could not be checked", r.Text);
        // Code review round 1 (0.3.0): the sentence must not say the reports list them, and it names them in one place.
        // Code review round 3: it names the option that lists them.
        Assert.Contains("the reports don't list them, because the run leaves out their types (add --all-types to list them), and they must not be treated as cut", r.Text);
        Assert.DoesNotContain("the reports list them as CannotCheck", r.Text);
        Assert.DoesNotContain("of them are of types", r.Text);
        // Code review round 2: none of the unchecked records is of a checked type, so no "except" on the reach sentence.
        Assert.Contains("and the game reaches all of its content records. 2 records could not be checked", r.Text);
        Assert.DoesNotContain("except the ones that could not be checked", r.Text);
    }

    [Fact]
    public void CannotCheck_OfALeftOutType_WithTypes_HasNoExcept()
    {
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Reached, 4), (Verdict.CannotCheck, 2)), [], typesGiven: true);
        Assert.Contains("all of the records of the types you chose. 2 records could not be checked", r.Text);
        Assert.Contains("(add their types to --types to list them)", r.Text);
        Assert.DoesNotContain("except the ones that could not be checked", r.Text);
    }

    [Fact]
    public void CannotCheck_SomeListedSomeLeftOut_SaysWhichAreListed()
    {
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Reached, 4), (Verdict.CannotCheck, 3)),
            [Verdict.CannotCheck], typesGiven: true);
        Assert.Equal(3, r.CannotCheck);
        Assert.Contains("3 records could not be checked", r.Text);
        Assert.Contains("the reports list 1 of them as CannotCheck (the run leaves out the other 2 by type; add their types to --types to list them), and they must not be treated as cut", r.Text);
        Assert.DoesNotContain("the reports list them as CannotCheck", r.Text);
    }

    [Fact]
    public void CannotCheck_OneLeftOut_IsSingular()
    {
        var r = ResultText.ForPlugin("MyMod.esm", Counts((Verdict.Reached, 4), (Verdict.CannotCheck, 1)), [], typesGiven: false);
        Assert.Contains("1 record could not be checked, because the plugin reader couldn't read it or its links; the reports don't list it, because the run leaves out its type (add --all-types to list it), and it must not be treated as cut.", r.Text);
    }

    [Fact]
    public void DamagedText_NamesThePluginOrTheMasterItIsOf()
    {
        Assert.Equal("A.esm can't be read: its header is empty, cut short or damaged. The file was not read.", ResultText.DamagedText("A.esm", "A.esm", true));
        var m = ResultText.DamagedText("Base.esm", "A.esm", false);
        Assert.Contains("(it is one of A.esm's masters, or a master of one of them)", m);
        Assert.DoesNotContain("or one of its masters", m);
    }

    [Fact]
    public void FindHeader_WithNoHits_HasNoDanglingSemicolon()
    {
        var h = ResultText.FindHeader("zzz", false, 0, []);
        Assert.Equal("=== \"zzz\": 0 records", h);
        Assert.Equal("=== \"a\" (whole word): 1 record; Maybe 1", ResultText.FindHeader("a", true, 1, [(Verdict.Maybe, 1)]));
    }

    // C7 and code review round 2: an option without its value, at the end or followed by another option, is a usage error.
    [Theory]
    [InlineData(new[] { "scan", "--types" }, 1)]
    [InlineData(new[] { "scan", "--types", "--all-types" }, 1)]
    [InlineData(new[] { "scan", "--plugin", "--verbose" }, 1)]
    public void OptionWithoutValue_IsUsageError(string[] args, int at)
    {
        var i = at;
        var e = Assert.Throws<UsageException>(() => Options.Value(args, ref i));
        Assert.Equal($"{args[at]} needs a value", e.Message);
    }

    [Fact]
    public void OptionValue_TakesTheNextArgument()
    {
        string[] args = ["scan", "--types", "WEAP,ARMO", "--all-types"];
        var i = 1;
        Assert.Equal("WEAP,ARMO", Options.Value(args, ref i));
        Assert.Equal(2, i);
    }

    [Theory]
    [InlineData("SamCoe", true)]
    [InlineData("Neon01", true)]
    [InlineData("Convo_Neon", true)]
    [InlineData("sam", true)]
    [InlineData("Coe Neon", false)]   // not consecutive: "convo" sits between them
    [InlineData("Sam_Neon", false)]
    [InlineData("", false)]
    [InlineData("_", false)]
    [InlineData("Neon02", false)]     // code review round 1: the digits were dropped, so this matched Neon01
    [InlineData("02", false)]
    [InlineData("01", true)]
    [InlineData("samcoe", true)]      // capital letters don't matter
    [InlineData("SAMCOE", true)]
    [InlineData("Neo", false)]        // whole words only
    [InlineData("Neon0", false)]
    public void WordQuery_MatchesRunsOfWholeWords(string query, bool expected) =>
        Assert.Equal(expected, Rules.HasWords("COM_Companion_SamCoe_Convo_Neon01", query));

    [Theory]
    [InlineData("SamCoe", true)]
    [InlineData("samcoe", true)]
    [InlineData("Sam", false)]        // an all-caps word stays one word
    public void WordQuery_AllCapsEditorId(string query, bool expected) =>
        Assert.Equal(expected, Rules.HasWords("SAMCOE_Quest", query));

    [Fact]
    public void WordKey_IsNullWithoutLettersOrDigits()
    {
        Assert.Null(Rules.WordKey("__"));
        Assert.Equal("samcoe01", Rules.WordKey("Sam_Coe01"));
    }
}
