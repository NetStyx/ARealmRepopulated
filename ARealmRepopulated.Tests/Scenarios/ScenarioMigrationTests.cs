using ARealmRepopulated.Core.Services.Scenarios.Migrations;
using ARealmRepopulated.Data.Appearance;
using ARealmRepopulated.Tests.Infrastructure;
using Shouldly;
using System.Linq;
using System.Text.Json.Nodes;

namespace ARealmRepopulated.Tests.Scenarios;

public class ScenarioMigrationTests {

    // the key as version 4 files store it, not today's constant
    private const string V4ActorNameKey = "Integration.General.Actor.Name";

    private const string V2ScenarioFile = "v2-1975ef01-990d-44d7-a955-c6fd4b1b3ff2.json";
    private const string V3ActorNamesFile = "v3-b9d6d283-0483-490b-b7b3-7e9d06d90f85.json";
    private const string V4ScenarioFile = "v4-6695e0ff-11d2-4368-97c7-fb881150c0c3.json";
    private const string V4HeightMultipliersFile = "v4-06e8c312-6d3f-4b2b-9fc5-850ed4bc9ffa.json";
    private const string V5TimeWindowFile = "v5-53fbf0cd-181a-47eb-9155-fa4503fb58c5.json";

    [Theory]
    [InlineData("v2-1975ef01-990d-44d7-a955-c6fd4b1b3ff2.json")]
    [InlineData("v2-2bc60476-07b2-4a78-9b2b-ad6f14f5878b.json")]
    [InlineData("v2-9c382d65-99c1-411a-8cb1-57d15cc74073.json")]
    public void ScenarioMigration_ConvertBase64ToStructuredObject(string fileName) {
        var jsonObject = ReadScenario(fileName);

        new V3ScenarioMigration().Upgrade(jsonObject);
    }

    [Fact]
    public void ScenarioMigration_MovesActorNamePrefixIntoStoredName() {
        var jsonObject = ReadScenario(V3ActorNamesFile);

        new V4ScenarioMigration().Upgrade(jsonObject);

        NpcNamed(jsonObject, "Bramblefox")["AdditionalData"]![V4ActorNameKey]!.GetValue<string>().ShouldBe("Arrp Bramblefox");
    }

    [Theory]
    [InlineData("NoAdditionalData")]
    [InlineData("UnrelatedIntegrationProperty")]
    [InlineData("EmptyActorName")]
    public void ScenarioMigration_WithoutActorName_LeavesAdditionalDataAlone(string npcName) {
        var jsonObject = ReadScenario(V3ActorNamesFile);
        var before = NpcNamed(jsonObject, npcName).ToJsonString();

        new V4ScenarioMigration().Upgrade(jsonObject);

        NpcNamed(jsonObject, npcName).ToJsonString().ShouldBe(before);
    }

    [Fact]
    public void ScenarioMigration_TurnsTheHeightMultiplierIntoTheHeight() {
        var jsonObject = ReadScenario(V4ScenarioFile);

        var modelData = new TestArrpModelData(64, 1f);
        new V5ScenarioMigration(modelData).Upgrade(jsonObject);

        var appearances = AppearancesOf(jsonObject);
        appearances.ShouldAllBe(a => !a.ContainsKey("HeightMultiplier"));
        appearances.Select(a => a["Height"]!.GetValue<byte>()).ShouldBe([(byte)100, (byte)64, (byte)100]);
        appearances.Select(a => a["Scale"]!.GetValue<float>()).ShouldBe([1f, 2f, 1f]);

        modelData.Lookups.ShouldBe([(0, NpcTribe.Midlander, NpcSex.Female, NpcBodyType.Normal, 2f)]);
    }

    [Fact]
    public void ScenarioMigration_BeyondTheHeightRange_FoldsTheRestIntoTheScale() {
        var jsonObject = ReadScenario(V4ScenarioFile);

        new V5ScenarioMigration(new TestArrpModelData(100, 4f)).Upgrade(jsonObject);

        var appearance = AppearanceOf(NpcNamed(jsonObject, "Trick"));
        appearance["Height"]!.GetValue<byte>().ShouldBe((byte)100);
        appearance["Scale"]!.GetValue<float>().ShouldBe(8f);
    }

    [Fact]
    public void ScenarioMigration_WithNumericCustomize_ReadsTheIds() {
        var jsonObject = ReadScenario(V4HeightMultipliersFile);

        var modelData = new TestArrpModelData(64, 1f);
        new V5ScenarioMigration(modelData).Upgrade(jsonObject);

        modelData.Lookups.ShouldContain((0, NpcTribe.Xaela, NpcSex.Male, NpcBodyType.Young, 2f));
        AppearanceOf(NpcNamed(jsonObject, "NumericCustomize"))["Height"]!.GetValue<byte>().ShouldBe((byte)64);
    }

    [Theory]
    [InlineData("UnknownTribe")]
    [InlineData("NonHuman")]
    public void ScenarioMigration_WithoutModelScale_DropsTheHeightMultiplierOnly(string npcName) {
        var jsonObject = ReadScenario(V4HeightMultipliersFile);
        var heightBefore = AppearanceOf(NpcNamed(jsonObject, npcName))["Height"]?.ToJsonString();

        new V5ScenarioMigration(new TestArrpModelData(64, 1f)).Upgrade(jsonObject);

        var appearance = AppearanceOf(NpcNamed(jsonObject, npcName));
        appearance.ContainsKey("HeightMultiplier").ShouldBeFalse();
        appearance["Height"]?.ToJsonString().ShouldBe(heightBefore);
        appearance["Scale"]!.GetValue<float>().ShouldBe(1.5f);
    }

    [Fact]
    public void ScenarioMigration_FromBeforeVersion4_KeepsTheGamesModelScale() {
        var jsonObject = ReadScenario(V2ScenarioFile);
        new V3ScenarioMigration().Upgrade(jsonObject);
        new V4ScenarioMigration().Upgrade(jsonObject);
        var before = AppearancesOf(jsonObject).Select(a => a.ToJsonString()).ToArray();

        var modelData = new TestArrpModelData(64, 1f);
        new V5ScenarioMigration(modelData).Upgrade(jsonObject);

        AppearancesOf(jsonObject).Select(a => a.ToJsonString()).ShouldBe(before);
        modelData.Lookups.ShouldBeEmpty();
    }

    [Fact]
    public void ScenarioMigration_StoresTheTimeWindowAsTimeOfDay() {
        var jsonObject = ReadScenario(V5TimeWindowFile);

        new V6ScenarioMigration().Upgrade(jsonObject);

        var time = jsonObject["Conditions"]!.AsArray().ShouldHaveSingleItem()!.AsObject();
        time["Start"]!.GetValue<string>().ShouldBe("20:00:00");
        time["End"]!.GetValue<string>().ShouldBe("00:00:00");
        time.ShouldNotContainKey("StartHour");
    }

    [Fact]
    public void ScenarioMigration_KeepsOnlyTheFirstConditionOfEachKind() {
        var jsonObject = JsonNode.Parse("""
            { "Conditions": [
                { "$condition": "EorzeaTime", "StartHour": 18, "EndHour": 6 },
                { "$condition": "Weather", "WeatherIds": [1] },
                { "$condition": "EorzeaTime", "StartHour": 8, "EndHour": 12 },
                { "$condition": "Chance", "Percent": 50 },
                { "$condition": "Chance", "Percent": 10 }
            ] }
            """)!.AsObject();

        new V6ScenarioMigration().Upgrade(jsonObject);

        var conditions = jsonObject["Conditions"]!.AsArray();
        conditions.Select(condition => condition!["$condition"]!.GetValue<string>()).ShouldBe(["EorzeaTime", "Weather", "Chance"]);
        conditions[0]!["Start"]!.GetValue<string>().ShouldBe("18:00:00");
        conditions[2]!["Percent"]!.GetValue<int>().ShouldBe(50);
    }

    [Fact]
    public void ScenarioMigration_MovesLipstickToMouth() {
        var jsonObject = ReadScenario(V5TimeWindowFile);
        var before = AppearancesOf(jsonObject).Select(a => a["Lipstick"]!.GetValue<byte>()).ToArray();

        new V7ScenarioMigration().Upgrade(jsonObject);

        AppearancesOf(jsonObject).ShouldAllBe(a => !a.ContainsKey("Lipstick"));
        AppearancesOf(jsonObject).Select(a => a["Mouth"]!.GetValue<byte>()).ShouldBe(before);
    }

    [Fact]
    public void ScenarioMigration_MovesTheLineIntoTalk_AndKeepsHowOftenItRepeats() {
        var timedEmoteTalkText = "Once, it ran for a set time";
        var endlessWaitingTalkText = "Again and again, it had no end";
        var timedMovementTalkText = "Again and again, its duration never counted";

        var jsonObject = JsonNode.Parse($$"""
            { "Npcs": [ { "Actions": [
                { "$action": "Emote", "Emote": 5, "NpcTalk": "{{timedEmoteTalkText}}", "Duration": 7 },
                { "$action": "Waiting", "NpcTalk": "{{endlessWaitingTalkText}}" },
                { "$action": "Movement", "NpcTalk": "{{timedMovementTalkText}}", "Duration": 4 },
                { "$action": "Waiting", "Duration": 3 }
            ] } ] }
            """)!.AsObject();

        new V8ScenarioMigration().Upgrade(jsonObject);

        var actions = jsonObject["Npcs"]![0]!["Actions"]!.AsArray();
        actions.ShouldAllBe(action => !action!.AsObject().ContainsKey("NpcTalk"));
        actions[0]!["Talk"]!["Text"]!.GetValue<string>().ShouldBe(timedEmoteTalkText);
        actions[0]!["Talk"]!["Repeat"]!.GetValue<string>().ShouldBe("Once");
        actions[1]!["Talk"]!["Text"]!.GetValue<string>().ShouldBe(endlessWaitingTalkText);
        actions[1]!["Talk"]!.AsObject().ShouldNotContainKey("Repeat");
        actions[2]!["Talk"]!["Text"]!.GetValue<string>().ShouldBe(timedMovementTalkText);
        actions[2]!["Talk"]!.AsObject().ShouldNotContainKey("Repeat");
        actions[3]!.AsObject().ShouldNotContainKey("Talk");
    }

    private static JsonObject ReadScenario(string fileName)
        => JsonNode.Parse(TestHelper.ReadEmbeddedResource(fileName))!.AsObject();

    private static JsonObject NpcNamed(JsonObject jsonObject, string name)
        => jsonObject["Npcs"]!.AsArray().Single(npc => npc!["Name"]!.GetValue<string>() == name)!.AsObject();

    private static JsonObject AppearanceOf(JsonObject npc)
        => npc["Appearance"]!.AsObject();

    private static JsonObject[] AppearancesOf(JsonObject jsonObject)
        => [.. jsonObject["Npcs"]!.AsArray().Select(npc => AppearanceOf(npc!.AsObject()))];

}
