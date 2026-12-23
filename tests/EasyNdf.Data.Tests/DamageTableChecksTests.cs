using EasyNdf.Data.Weapons;

namespace EasyNdf.Data.Tests;

public class DamageTableChecksTests
{
    private const string Families = """
        // Ne pas éditer
        ResistanceFamily_avion is 0
        ResistanceFamily_blindage is 1

        DamageFamily_ap is 0
        DamageFamily_he is 1
        """;

    private const string Lists = """
        Generated_ResistanceFamily_Enum is TResistanceFamilyList
        (
            Values = [
                "ResistanceFamily_avion",
                "ResistanceFamily_blindage",
            ]
        )
        Generated_DamageFamily_Enum is TDamageFamilyList
        (
            Values = [
                "DamageFamily_ap",
                "DamageFamily_he",
            ]
        )
        """;

    private const string Table = """
        private DamageResistanceParams is TGameplayDamageResistanceContainer
        (
            ResistanceFamilyCounts = [
                (ResistanceFamily_avion, 1),
                (ResistanceFamily_blindage, 2),
            ]
            DamageFamilyCounts = [
                (DamageFamily_ap, 2),
                (DamageFamily_he, 1),
            ]
            Values =
            [
                //AP_1
                [2.0, 1.0, 1.0,],
                //AP_2
                [
                    4.0,
                    2.0,
                    1.0,
                ],
                //HE_1
                [1.0, 0.5, 3,],
            ]
        )
        """;

    [Fact]
    public void AMatchingTableHasNoProblems() => Assert.Empty(DamageTableChecks.Find(Families, Lists, Table));

    [Fact]
    public void TwoFamiliesWithOneNumberAreFound()
    {
        // a second mod adds its family with the number the first mod's has
        string families = Families + "\nResistanceFamily_era is 2\nResistanceFamily_slat is 2\n";
        string lists = Lists.Replace("\"ResistanceFamily_blindage\",", "\"ResistanceFamily_blindage\",\n\"ResistanceFamily_era\",\n\"ResistanceFamily_slat\",");
        List<DamageTableProblem> found = DamageTableChecks.Find(families, lists, null);
        Assert.Contains(found, p => p is { Kind: DamageTableProblemKind.SameNumber, First: "ResistanceFamily_era", Second: "ResistanceFamily_slat", Number: 2 });
        Assert.Contains(found, p => p is { Kind: DamageTableProblemKind.NotItsPlace, First: "ResistanceFamily_slat", Number: 2, Place: 3 });
        Assert.Equal(2, found.Count);
    }

    [Fact]
    public void DamageAndResistanceNumbersAreCheckedApart() =>
        // DamageFamily_ap and ResistanceFamily_avion are both 0, as in the game
        Assert.DoesNotContain(DamageTableChecks.Find(Families, null, null), p => p.Kind == DamageTableProblemKind.SameNumber);

    [Fact]
    public void ARowOfTheWrongLengthIsNamedByItsDamageFamilyLevel()
    {
        string table = Table.Replace("[1.0, 0.5, 3,]", "[1.0, 0.5, 3, 0.0, 0.0,]");
        DamageTableProblem problem = Assert.Single(DamageTableChecks.Find(null, null, table));
        Assert.Equal(new DamageTableProblem(DamageTableProblemKind.RowLength, "DamageFamily_he_1", Has: 5, Need: 3), problem);
    }

    [Fact]
    public void TooFewRowsAreFound()
    {
        string table = Table.Replace("(DamageFamily_he, 1)", "(DamageFamily_he, 2)");
        DamageTableProblem problem = Assert.Single(DamageTableChecks.Find(null, null, table));
        Assert.Equal(new DamageTableProblem(DamageTableProblemKind.RowCount, Has: 3, Need: 4), problem);
    }

    [Fact]
    public void NumbersTooBigForTheChecksDoNotStopThem()
    {
        // a typed number past what the checks count to: the run goes on; the table's own rows are still judged
        string families = Families + "\nResistanceFamily_era is 99999999999\n";
        Assert.Empty(DamageTableChecks.Find(families, Lists, null));
        string table = Table.Replace("(DamageFamily_he, 1)", "(DamageFamily_he, 2000000000)");
        DamageTableProblem problem = Assert.Single(DamageTableChecks.Find(null, null, table));
        Assert.Equal(new DamageTableProblem(DamageTableProblemKind.RowCount, Has: 3, Need: 2000000002), problem);
        Assert.Empty(DamageTableChecks.Find(null, null, Table.Replace("(DamageFamily_he, 1)", "(DamageFamily_he, 99999999999)")));
    }

    [Fact]
    public void ATableNotFoundWholeIsNotJudged() =>
        Assert.Empty(DamageTableChecks.Find(null, null, Table[..Table.IndexOf("//HE_1", StringComparison.Ordinal)]));
}
