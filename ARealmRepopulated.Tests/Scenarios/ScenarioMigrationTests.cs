using ARealmRepopulated.Core.Json;
using ARealmRepopulated.Core.Services.Scenarios.Migrations;
using ARealmRepopulated.Data.Appearance;
using ARealmRepopulated.Data.Scenarios;
using ARealmRepopulated.Tests.Infrastructure;
using Shouldly;
using System;
using System.Linq;
using System.Text.Json;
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

        var scenario = jsonObject.Deserialize<ScenarioData>(JsonOptions.ArrpDefaults);
        var time = scenario.ShouldNotBeNull().Conditions.ShouldHaveSingleItem().ShouldBeOfType<ScenarioEorzeaTimeCondition>();
        time.Start.ShouldBe(new TimeOnly(20, 0));
        time.End.ShouldBe(TimeOnly.MinValue);
        jsonObject["Conditions"]![0]!.AsObject().ShouldNotContainKey("StartHour");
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

        var scenario = jsonObject.Deserialize<ScenarioData>(JsonOptions.ArrpDefaults).ShouldNotBeNull();
        scenario.Conditions.Count.ShouldBe(3);
        scenario.Conditions[0].ShouldBeOfType<ScenarioEorzeaTimeCondition>().Start.ShouldBe(new TimeOnly(18, 0));
        scenario.Conditions[1].ShouldBeOfType<ScenarioWeatherCondition>();
        scenario.Conditions[2].ShouldBeOfType<ScenarioChanceCondition>().Percent.ShouldBe(50f);
    }

    [Fact]
    public void ScenarioMigration_MovesLipstickToMouth() {
        var jsonObject = ReadScenario(V5TimeWindowFile);
        var before = AppearancesOf(jsonObject).Select(a => a["Lipstick"]!.GetValue<byte>()).ToArray();

        new V7ScenarioMigration().Upgrade(jsonObject);

        AppearancesOf(jsonObject).ShouldAllBe(a => !a.ContainsKey("Lipstick"));
        var scenario = jsonObject.Deserialize<ScenarioData>(JsonOptions.ArrpDefaults).ShouldNotBeNull();
        scenario.Npcs.Select(n => n.Appearance.Mouth.GetValueOrDefault()).ShouldBe(before);
    }

    [Fact]
    public void ScenarioMigration_MovesTheLineIntoTalk_AndKeepsHowOftenItRepeats() {
        var jsonObject = JsonNode.Parse("""
            { "Npcs": [ { "Actions": [
                { "$action": "Emote", "Emote": 5, "NpcTalk": "Once, it ran for a set time", "Duration": 7 },
                { "$action": "Waiting", "NpcTalk": "Again and again, it had no end" },
                { "$action": "Movement", "NpcTalk": "Again and again, its duration never counted", "Duration": 4 },
                { "$action": "Waiting", "Duration": 3 }
            ] } ] }
            """)!.AsObject();

        new V8ScenarioMigration().Upgrade(jsonObject);

        jsonObject["Npcs"]![0]!["Actions"]!.AsArray().ShouldAllBe(action => !action!.AsObject().ContainsKey("NpcTalk"));
        var actions = jsonObject.Deserialize<ScenarioData>(JsonOptions.ArrpDefaults).ShouldNotBeNull().Npcs.ShouldHaveSingleItem().Actions;
        actions[0].Talk.Text.ShouldBe("Once, it ran for a set time");
        actions[0].Talk.Repeat.ShouldBe(ScenarioTalkRepeat.Once);
        actions[1].Talk.Text.ShouldBe("Again and again, it had no end");
        actions[1].Talk.Repeat.ShouldBe(ScenarioTalkRepeat.WhilePlayerIsClose);
        actions[2].Talk.Repeat.ShouldBe(ScenarioTalkRepeat.WhilePlayerIsClose);
        actions[3].Talk.Text.ShouldBeEmpty();
        actions.ShouldAllBe(action => action.Talk.RepeatInterval == 15f);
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
