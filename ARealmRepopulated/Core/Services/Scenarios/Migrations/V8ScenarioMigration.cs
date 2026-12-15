using ARealmRepopulated.Core.Json;
using System.Text.Json.Nodes;

namespace ARealmRepopulated.Core.Services.Scenarios.Migrations;

[ScenarioMigration(Version = 8, Description = "Move the line of an action into Talk, and keep its repeat as it was: an action that ran for a set duration said its line once")]
public class V8ScenarioMigration : IScenarioMigration {

    // version 7 had no repeat setting: an action said its line once when it ran for a set Duration,
    // and every 15 s otherwise. Only these actions counted their Duration.
    private static readonly HashSet<string> TimedActionKinds = ["Waiting", "Timeline", "Emote", "Idle"];

    public void Upgrade(JsonObject jsonObject) {
        foreach (var npc in jsonObject["Npcs"]?.AsArray() ?? []) {
            foreach (var action in npc?["Actions"]?.AsArray() ?? []) {
                if (action is JsonObject actionObject)
                    MoveTalk(actionObject);
            }
        }
    }

    private static void MoveTalk(JsonObject action) {
        if (!action.Remove("NpcTalk", out var text) || text == null)
            return;

        var talk = new JsonObject { ["Text"] = text };

        var kind = action["$action"].GetStringOrNull() ?? "";
        var duration = action["Duration"].GetFloatOrNull() ?? 0f;
        if (TimedActionKinds.Contains(kind) && duration > 0)
            talk["Repeat"] = "Once";

        action["Talk"] = talk;
    }
}
