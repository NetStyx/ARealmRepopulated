using ARealmRepopulated.Core.Json;
using System.Text.Json.Nodes;

namespace ARealmRepopulated.Core.Services.Scenarios.Migrations;

[ScenarioMigration(Version = 8, Description = "Move the talk line of an action into the new talk object")]
public class V8ScenarioMigration : IScenarioMigration {

    // version 7 had no repeat setting: an action said its line once when it was timed, and every 15 s when waiting endlessly
    private static readonly HashSet<string> TimedActions = ["Waiting", "Timeline", "Emote", "Idle"];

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
        if (TimedActions.Contains(kind) && duration > 0)
            talk["Repeat"] = "Once";

        action["Talk"] = talk;
    }
}
