using ARealmRepopulated.Data.Scenarios;

namespace ARealmRepopulated.Core.Services.Scenarios;

public static class ScenarioNpcBehaviorDataExtensions {

    public static ScenarioNpcRunBehavior ToRunBehavior(this ScenarioNpcBehaviorData behavior)
        => new(new(behavior.TrackPlayer ? ScenarioTargetKind.Player : ScenarioTargetKind.Nobody));
}
