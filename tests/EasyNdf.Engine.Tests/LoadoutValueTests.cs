using System.Text;
using EasyNdf.Engine.Editing;

namespace EasyNdf.Engine.Tests;

/// <summary>
/// What WARNO refuses in an object as a whole: a loadout's ammo boxes, turrets and ammunition, a thing given twice in an
/// array or a MAP, and a text key that is none. Each was tried on the game's own mod generation.
/// </summary>
public class LoadoutValueTests
{
    private static readonly ValueGuide Guide = ValueGuide.Read(new MemoryStream(Encoding.UTF8.GetBytes("""
        {"types": {
          "TUnitUIModuleDescriptor": {"NameToken": {"valueType": "text key (into the game's translated texts)", "typeCertain": true}, "UnitRole": {"valueType": "string", "typeCertain": true}},
          "TSupplyDescriptor": {"AmmunitionSupplyBySecond": {"valueType": "int", "typeCertain": true}}
        }}
        """)));

    private static string Weapon(string more = "", string ammunition = "    Ammunition = $/GFX/Weapon/Ammo_A\n", int box = 0, string tag = "    EffectTag = \"Fire\"\n") =>
        "TMountedWeaponDescriptor\n(\n    AmmoBoxIndex = " + box + "\n" + ammunition + tag + more + ")";

    private static string Turret(int bone, string weapons, string kind = "TTurretTwoAxisDescriptor", string more = "", string tag = "    Tag = \"tourelle\"\n") =>
        kind + "\n(\n" + tag + more + "    MountedWeaponDescriptorList = [ " + weapons + " ]\n    YulBoneOrdinal = " + bone + "\n)";

    private static string[] ProblemsOf(params string[] turrets) => ProblemsIn("export WeaponDescriptor_A is TWeaponManagerModuleDescriptor\n(\n    Salves = [ 10, 20 ]\n    TurretDescriptorList = [ " + string.Join(",\n", turrets) + " ]\n)\n");

    private static string[] ProblemsIn(string text) => [.. ValueChecker.Check(text, Guide).Select(problem => problem.Kind + " " + problem.Name + " " + problem.Value)];

    private const string Master = "    MasterTurretYulBoneOrdinal = ";

    [Fact]
    public void A_loadout_of_the_games_kind_has_nothing_marked() =>
        Assert.Empty(ProblemsOf(Turret(1, Weapon()), Turret(2, Weapon(box: 1), more: Master + "1\n"), Turret(3, Weapon(box: 1), "TTurretUnitDescriptor"), Turret(4, Weapon(), "TTurretInfanterieDescriptor", tag: "")));

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    public void An_ammo_box_the_loadout_does_not_have_is_marked(int box) =>
        Assert.Equal("NoSuchAmmoBox AmmoBoxIndex " + box, Assert.Single(ProblemsOf(Turret(1, Weapon(box: box)))));

    [Fact]
    public void A_turret_is_set_only_on_one_that_is_there_and_turns_on_its_own()
    {
        Assert.Equal("NoSuchMasterTurret MasterTurretYulBoneOrdinal 5", Assert.Single(ProblemsOf(Turret(1, Weapon()), Turret(2, Weapon(), more: Master + "5\n"))));
        Assert.Equal("MasterTurretOnAnother MasterTurretYulBoneOrdinal 2", Assert.Single(ProblemsOf(Turret(1, Weapon()), Turret(2, Weapon(), more: Master + "1\n"), Turret(3, Weapon(), more: Master + "2\n"))));
        Assert.Equal("FixedTurretOnAnother MasterTurretYulBoneOrdinal 1", Assert.Single(ProblemsOf(Turret(1, Weapon()), Turret(2, Weapon(), "TTurretUnitDescriptor", Master + "1\n"))));
        // one of two on the same part of the model is enough to break it, and the turret is named by its own number
        Assert.Equal(3, Assert.Single(ValueChecker.Check("WeaponDescriptor_A is TWeaponManagerModuleDescriptor( TurretDescriptorList = [ " + Turret(1, Weapon()) + ", " + Turret(2, Weapon()) + ", " + Turret(2, Weapon(), more: Master + "1\n")
            + ", " + Turret(3, Weapon(), more: Master + "2\n") + " ] )", Guide)).Index);
    }

    [Fact]
    public void A_turret_needs_its_Tag_and_a_weapon_its_EffectTag()
    {
        Assert.Equal("TurretWithoutTag Tag ", Assert.Single(ProblemsOf(Turret(1, Weapon(), tag: ""))));
        Assert.Equal("TurretWithoutTag Tag nil", Assert.Single(ProblemsOf(Turret(1, Weapon(), "TTurretUnitDescriptor", tag: "    Tag = \"\"\n"))));
        Assert.Equal("MissingValue EffectTag ", Assert.Single(ProblemsOf(Turret(1, Weapon(tag: "")))));
    }

    [Fact]
    public void A_weapon_without_ammunition_is_marked_unless_its_turret_is_one_the_game_takes()
    {
        string bare = Weapon(ammunition: "", tag: "");
        // beside one that has some, with a value that goes with it, on a turret set on another, or with none in the whole loadout
        Assert.Equal("MixedAmmunition Ammunition ", Assert.Single(ProblemsOf(Turret(1, Weapon() + ", " + bare))));
        Assert.Equal("MixedAmmunition Ammunition nil", Assert.Single(ProblemsOf(Turret(1, Weapon() + ", " + Weapon(ammunition: "    Ammunition = nil\n", tag: "")))));
        Assert.Equal("MissingValue Ammunition ", Assert.Single(ProblemsOf(Turret(1, Weapon()), Turret(2, Weapon("    TraitsToken = [ \"STAT\" ]\n", "", tag: "")))));
        Assert.Equal("DryTurretOnAnother Ammunition ", Assert.Single(ProblemsOf(Turret(1, Weapon()), Turret(2, bare, more: Master + "1\n"))));
        Assert.Equal("NoAmmunition Ammunition ", Assert.Single(ProblemsOf(Turret(1, bare), Turret(2, bare))));
        // a turret of such weapons alone, with nothing left on them, is taken
        Assert.Empty(ProblemsOf(Turret(1, Weapon()), Turret(2, Weapon("    ShowDispersion = false\n    TraitsToken = [ ]\n", "", tag: ""))));
    }

    [Fact]
    public void A_loadout_without_a_turret_is_marked() =>
        Assert.Equal("MissingValue TurretDescriptorList nil", Assert.Single(ProblemsIn("WeaponDescriptor_A is TWeaponManagerModuleDescriptor\n(\n    Salves = [ 1 ]\n    TurretDescriptorList = [ ]\n)\n")));

    [Fact]
    public void A_key_given_twice_in_any_MAP_is_marked()
    {
        Assert.Equal("KeyGivenTwice Ranges EVision/Low", Assert.Single(ProblemsIn("A is TScanner\n(\n    Ranges = MAP [ ( EVision/Low, 1.0 ), ( EVision/High, 2.0 ), ( EVision/Low, 3.0 ) ]\n)\n")));
        // the same text in either quotes is one key; a MAP of its own goes by its name
        Assert.Equal("KeyGivenTwice Costs 'US'", Assert.Single(ProblemsIn("Costs is MAP\n[\n    (\"US\", [1]),\n    ('US', [2]),\n]\n")));
        // a list is no MAP, and a long MAP is looked through the same way
        Assert.Empty(ProblemsIn("Costs is [ (1, 2), (1, 3) ]\n"));
        string longOne = string.Join(", ", Enumerable.Range(0, 30).Select(key => "(Key_" + key + ", 1)"));
        Assert.Empty(ProblemsIn("Costs is MAP [ " + longOne + " ]\n"));
        Assert.Equal("KeyGivenTwice Costs Key_7", Assert.Single(ProblemsIn("Costs is MAP [ " + longOne + ", (Key_7, 2) ]\n")));
    }

    [Fact]
    public void An_ability_or_a_divisions_unit_is_given_once()
    {
        Assert.Equal(["ItemGivenTwice DefaultSkillList Capacite_A", "EmptyItem DefaultSkillList nil"],
            ProblemsIn("A is TCapaciteModuleDescriptor\n(\n    DefaultSkillList = [ $/GFX/EffectCapacity/Capacite_A, $/GFX/EffectCapacity/Capacite_B, ~/Capacite_A, nil ]\n)\n"));
        static string Rule(string unit) => "TDeckUniteRule( UnitDescriptor = $/GFX/Unit/" + unit + " MaxPackNumber = 1 )";
        Assert.Equal("ItemGivenTwice UnitRuleList Descriptor_Unit_A", Assert.Single(ProblemsIn("A_Rule is TDeckDivisionRule\n(\n    UnitRuleList = [ " + Rule("Descriptor_Unit_A") + ", " + Rule("Descriptor_Unit_B") + ", " + Rule("Descriptor_Unit_A") + " ]\n)\n")));
    }

    [Theory]
    [InlineData("'HMNGALJGAU'", true)]
    [InlineData("'a_1'", true)]
    [InlineData("''", true)]
    [InlineData("'My Tank'", false)]
    [InlineData("\"ABCDEFGHIJK\"", false)]
    public void A_text_key_has_up_to_10_letters_digits_or_underscores(string key, bool fits)
    {
        string[] problems = ProblemsIn("A is TUnitUIModuleDescriptor\n(\n    NameToken = " + key + "\n    UnitRole = 'a role of its own'\n)\n");
        Assert.Equal(fits ? [] : ["BadTextKey NameToken " + key], problems);
    }
}
