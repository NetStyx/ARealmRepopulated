using ARealmRepopulated.Data.Scenarios;

namespace ARealmRepopulated.Core.Services.Scenarios;

public static class ScenarioNpcBehaviorDataExtensions {

    public static ScenarioNpcRunBehavior ToRunBehavior(this ScenarioNpcBehaviorData behavior) {
        var lookAt = behavior.TrackPlayer ? ScenarioTargetKind.Player : ScenarioTargetKind.Nobody;
        return new ScenarioNpcRunBehavior(LookAt: new ScenarioTarget { Kind = lookAt });
    }
}
