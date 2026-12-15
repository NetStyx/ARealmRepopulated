using ARealmRepopulated.Core.Native;
using ARealmRepopulated.Core.Services.Npcs;
using ARealmRepopulated.Core.Services.Scenarios.Actions.Pathing;
using ARealmRepopulated.Core.Services.Scenarios.Actions.Pathing.Segments;
using ARealmRepopulated.Core.SpatialMath;
using ARealmRepopulated.Data.Scenarios;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Common.Math;

namespace ARealmRepopulated.Core.Services.Scenarios;

public unsafe class Scenario(IPluginLog log) {

    public Guid ScenarioInstance { get; } = Guid.NewGuid();
    public List<ScenarioNpc> Npcs { get; } = [];
    public int CurrentScenarioSegment { get; private set; } = 0;
    public bool IsLooping { get; set; } = false;
    public ScenarioStatistics Statistics { get; } = new();

    public TimeSpan DelayBetweenRuns {
        get;
        set {
            field = value;
            Statistics.DelayBetweenRuns = value;
        }
    } = TimeSpan.Zero;

    private double _currentDelay = 0;
    private bool _isWaitingForNextRun = false;

    public bool HasStarted
        => CurrentScenarioSegment != 0;

    public bool IsFinished
        => HasStarted && Npcs.All(n => n.CurrentAction.IsEmpty);

    public bool IsSyncing
        => Npcs.All(n => n.CurrentAction.IsSync || n.CurrentAction.IsEmpty);

    public bool IsWaitingEndlessly
        => Npcs.Any(n => n.IsWaitingEndlessly);

    public bool IsEnding { get; set; }

    public bool FadeOut() {
        Npcs.ForEach(n => n.Actor.Fade(-0.10f));
        return Npcs.All(n => n.Actor.IsFadedOut());
    }

    public void WaitForNextRun(TimeSpan time) {

        if (!_isWaitingForNextRun) {
            _isWaitingForNextRun = true;
            log.Debug($"[{ScenarioInstance.AsHexString()}] Scenario loop finished.");
            if (DelayBetweenRuns.TotalMilliseconds > 0) {
                log.Debug($"[{ScenarioInstance.AsHexString()}] Waiting {DelayBetweenRuns.TotalSeconds} seconds before next run.");
            }
        }

        var delay = Statistics.IsLoopingTooFast ? DelayBetweenRuns + TimeSpan.FromSeconds(1) : DelayBetweenRuns;
        _currentDelay += time.TotalMilliseconds;
        if (_currentDelay < delay.TotalMilliseconds) {
            return;
        }

        log.Debug($"[{ScenarioInstance.AsHexString()}] Starting next scenario loop");
        _isWaitingForNextRun = false;
        _currentDelay = 0;
        CurrentScenarioSegment = 0;
        Npcs.ForEach(n => n.Reset());
    }

    public void Advance(TimeSpan time) {
        Statistics.Tick(time);
        if (IsSyncing) {
            log.Debug($"[{ScenarioInstance.AsHexString()}] [{CurrentScenarioSegment}] Advancing to segment {CurrentScenarioSegment + 1}");
            CurrentScenarioSegment++;
        }

        Npcs.ForEach(n => n.Advance(time));

        if (IsFinished) {
            Statistics.Lap();
        }
    }

    public void Proximity() {
        Npcs.ForEach(n => n.Proximity());
    }
}

public unsafe class ScenarioNpc(IPluginLog log, IObjectTable objectTable) {

    public string Identifier { get; set; } = "";
    public int CurrentScenarioSegment { get; set; } = 0;
    public string Name { get; set; } = "";
    public Scenario Scenario { get; set; } = null!;

    public ScenarioNpcRunBehavior InitialBehavior {
        get;
        set {
            field = value;
            _behavior = value;
        }
    } = ScenarioNpcRunBehavior.Default;

    private ScenarioNpcRunBehavior _behavior = ScenarioNpcRunBehavior.Default;

    public NpcActor Actor { get; set; } = null!;

    private readonly List<ScenarioNpcAction> _actions = [];
    private readonly Queue<ScenarioNpcAction> _scenarioActions = new();

    public ScenarioNpcActionExecution CurrentAction { get; private set; } = ScenarioNpcActionExecution.Default;

    public bool IsWaitingEndlessly => CurrentAction.PendingProximityTrigger is { IsEndless: true } || CurrentAction.Action switch {
        ScenarioNpcWaitingAction => CurrentAction.IsEndless,
        ScenarioNpcEmoteAction emote => CurrentAction.IsEndless && (emote.Loop || Actor.IsLoopingEmote(emote.Emote)),
        ScenarioNpcIdleAction idle => CurrentAction.IsEndless && idle.PoseState > 0,
        ScenarioNpcTimelineAction timeline => CurrentAction.IsEndless && timeline.ActionSlots.Any(t => t.WaitUntilFinished && Actor.IsLoopingTimeline(t.TimelineId) && Actor.IsPlayingTimeline(t.TimelineId)),
        _ => false,
    };

    private readonly float _proximityChatDistance = 10f;
    private readonly float _proximityLookDistance = 4f;

    private GameObject* Player => (GameObject*)objectTable.LocalPlayer!.Address;

    public void SetActions(List<ScenarioNpcAction> actions) {
        var npcActions = actions.Where(a => a.Enabled).ToList();
        if (npcActions.Count == 0) {
            // an actor without actions waits endlessly, which also holds the other actors at their first sync.
            npcActions.Add(new ScenarioNpcWaitingAction());
        }

        // attach a sync node at the end to make sure the scenario actually finishes.
        if (npcActions.LastOrDefault() is not ScenarioNpcSyncAction) {
            npcActions.Add(new ScenarioNpcSyncAction());
        }

        _actions.Clear();
        _actions.AddRange(npcActions);
    }

    public void Reset() {
        Actor.Reset();
        _behavior = InitialBehavior;
    }

    public void Advance(TimeSpan time) {
        if (CurrentAction.IsFinished || CurrentScenarioSegment != Scenario.CurrentScenarioSegment) {
            CurrentScenarioSegment = Scenario.CurrentScenarioSegment;
            CurrentAction = SetupNextAction();
            log.Debug($"[{Scenario.ScenarioInstance.AsHexString()}] [{CurrentScenarioSegment}] [{Identifier}:{Name}] Starting action '{CurrentAction.Action}'");

            if (CurrentAction.Action.FindModifier<ScenarioNpcActionBehavior>() is { } actionBehavior) {
                if (actionBehavior.OverrideDefault) {
                    _behavior = _behavior with { LookAt = actionBehavior.LookAt };
                }

                UpdateLookAt();
            }
        }

        if (CurrentAction.PendingProximityTrigger is { } proximityTrigger) {
            AdvanceProximityTrigger(proximityTrigger, time);
            if (CurrentAction.PendingProximityTrigger != null || CurrentAction.IsFinished)
                return;
        }

        if (CurrentAction.IsSync || CurrentAction.IsEmpty)
            return;

        // after spawning it takes a few frames until the actor settled into a stable animation state
        if (CurrentAction.Action.RequiresReadyActor && !Actor.IsReady())
            return;

        switch (CurrentAction.Action) {
            case ScenarioNpcMovementAction movement:
                AdvanceSimpleMovement(movement, time);
                break;

            case ScenarioNpcPathAction pathMovement:
                AdvancePathMovement(pathMovement, time);
                break;

            case ScenarioNpcRotationAction rotation:
                AdvanceRotation(rotation, time);
                break;

            case ScenarioNpcEmoteAction emote:
                AdvanceEmote(emote, time);
                break;

            case ScenarioNpcIdleAction idle:
                AdvanceIdle(idle, time);
                break;

            case ScenarioNpcTimelineAction timeline:
                AdvanceTimeline(timeline, time);
                break;

            case ScenarioNpcSpawnAction spawn:
                AdvanceSpawn(spawn);
                break;

            case ScenarioNpcDespawnAction despawn:
                AdvanceDespawn(despawn);
                break;

            default:
                AdvanceTime(time);
                break;
        }

        CurrentAction.IsStarted = true;
    }

    public void Proximity() {
        UpdateLookAt();

        if (CurrentAction.PendingProximityTrigger is { } proximityTrigger) {
            CurrentAction.IsPlayerInTriggerRadius = Actor.GetDistanceTo(Player) <= proximityTrigger.Radius;
            return;
        }

        var isPlayerInTalkRange = Actor.GetDistanceTo(Player) <= _proximityChatDistance;
        var hasPlayerArrived = isPlayerInTalkRange && !CurrentAction.IsPlayerInTalkRange;
        CurrentAction.IsPlayerInTalkRange = isPlayerInTalkRange;
        if (!isPlayerInTalkRange) {
            return;
        }

        var talk = CurrentAction.Action.Talk;
        if (string.IsNullOrWhiteSpace(talk.Text)) {
            return;
        }

        var now = DateTime.Now;
        if (!CurrentAction.IsTalkDue(talk, hasPlayerArrived, now)) {
            return;
        }

        float wordsPerMinute = 150;
        float wordsInText = talk.Text.Split(' ').Length + 1;

        var duration = wordsInText / wordsPerMinute * 60;
        if (duration < 1)
            duration = 1;

        Actor.Talk(talk.Text, duration);
        CurrentAction.LastTalkTime = now;
    }

    private void UpdateLookAt() {
        if (!Actor.CanTrack())
            return;

        if (CurrentAction.PendingProximityTrigger == null && CurrentAction.Action is ScenarioNpcEmoteAction emote && TryResolveScenarioTarget(emote.Target, out var emoteTarget) && emoteTarget != null)
            return;

        if (TryLookAt(CurrentAction.Action.FindModifier<ScenarioNpcActionBehavior>()?.LookAt) || TryLookAt(_behavior.LookAt))
            return;

        TryLookAt(InitialBehavior.LookAt);
    }

    private bool TryLookAt(ScenarioTarget? lookAt) {
        if (!TryResolveScenarioTarget(lookAt, out var target))
            return false;

        if (target == null || (target == Player && Actor.GetDistanceTo(target) > _proximityLookDistance)) {
            Actor.LookAtNothing();
        } else {
            Actor.LookAt(target);
        }
        return true;
    }

    private bool TryResolveScenarioTarget(ScenarioTarget? target, out GameObject* resolved) {
        resolved = null;
        if (target == null) {
            return false;
        }

        switch (target.Kind) {
            case ScenarioTargetKind.None:
                return true;

            case ScenarioTargetKind.Player:
                resolved = Player;
                return true;

            case ScenarioTargetKind.Actor:
                var actor = Scenario.Npcs.FirstOrDefault(n => n != this && n.Identifier == target.ActorIdentifier)?.Actor;
                resolved = actor != null && actor.IsDrawn() ? (GameObject*)actor.Address : null;
                return resolved != null;

            default:
                return false;
        }
    }

    private void AdvanceSpawn(ScenarioNpcSpawnAction _) {
        Actor.Spawn();
        CurrentAction.IsFinished = true;
    }

    private void AdvanceDespawn(ScenarioNpcDespawnAction _) {
        Actor.Fade(-0.10f);
        if (Actor.IsFadedOut()) {
            Actor.Despawn();
            Actor.SetMovementAnimation(NpcAppearanceService.Animations.Idle);
            CurrentAction.IsFinished = true;
        }
    }

    private void AdvanceEmote(ScenarioNpcEmoteAction action, TimeSpan delta) {
        if (!CurrentAction.IsStarted || (action.Loop && !Actor.IsPlayingEmote(action.Emote, action.PoseState))) {
            var emoteTarget = TryResolveScenarioTarget(action.Target, out var target) ? target : null;

            Actor.PlayEmote(action.Emote, action.InteractWithLayout, emoteTarget);
        }

        CurrentAction.CurrentDuration += (float)delta.TotalSeconds;

        Actor.HoldEmotePose(action.Emote, action.PoseState);

        var isLoopingEmote = Actor.IsLoopingEmote(action.Emote);

        if (!action.Loop) {
            if (!Actor.IsPlayingEmote(action.Emote, action.PoseState) || (isLoopingEmote && CurrentAction.IsDurationExceeded)) {
                CurrentAction.IsFinished = true;
                if (isLoopingEmote && !action.StayInEmotePose) {
                    Actor.ResetMode();
                }
            }
        } else {
            if (CurrentAction.IsDurationExceeded) {
                CurrentAction.IsFinished = true;
                if (isLoopingEmote && !action.StayInEmotePose) {
                    Actor.ResetMode();
                }
            }
        }
    }

    private void AdvanceIdle(ScenarioNpcIdleAction action, TimeSpan delta) {
        if (!CurrentAction.IsStarted) {
            Actor.ResetMode();
            Actor.SetPose(PoseType.Idle, action.PoseState);
        }

        CurrentAction.CurrentDuration += (float)delta.TotalSeconds;

        if ((action.PoseState == 0 && CurrentAction.IsEndless) || CurrentAction.IsDurationExceeded) {
            CurrentAction.IsFinished = true;
        }
    }

    private void AdvanceTimeline(ScenarioNpcTimelineAction action, TimeSpan delta) {
        if (!CurrentAction.IsStarted) {
            Actor.SetMode(CharacterModes.None, 0);
            foreach (var timeline in action.ActionSlots) {
                Actor.PlayTimeline(timeline.TimelineId);
            }
        }

        CurrentAction.CurrentDuration += (float)delta.TotalSeconds;

        if (CurrentAction.IsEndless) {
            CurrentAction.IsFinished = !action.ActionSlots.Any(t => t.WaitUntilFinished && Actor.IsPlayingTimeline(t.TimelineId));
        } else if (CurrentAction.IsDurationExceeded) {
            CurrentAction.IsFinished = true;
        }

    }

    private void AdvancePathMovement(ScenarioNpcPathAction action, TimeSpan delta) {

        if (!CurrentAction.Pathfinder.IsPathReady) {
            if (CurrentAction.IsFinished)
                FinishMovement();
            return;
        }

        Actor.SetMovementMotion(CurrentAction.Pathfinder.CurrentSpeedValue);

        if (!CurrentAction.Pathfinder.IsUserReady) {
            var currentRotation = Actor.GetRotation();
            var targetRotation = Actor.GetPosition().DirectionTo((Vector3)CurrentAction.Pathfinder.FirstTargetPoint);
            if (!RotationExtension.AlmostEqual(currentRotation, targetRotation)) {
                var rotationStep = NpcActor.TurningSpeed * (float)delta.TotalSeconds;
                var newRotation = RotationExtension.RotateToward(currentRotation, targetRotation, rotationStep);

                Actor.SetRotation(newRotation);
                return;
            }

            CurrentAction.Pathfinder.IsUserReady = true;
        }

        CurrentAction.Pathfinder.Update((float)delta.TotalSeconds, out var nextPos, out var yaw);
        Actor.SetPosition(nextPos);
        Actor.SetRotation(yaw);

        if (CurrentAction.Pathfinder.IsFinished)
            FinishMovement();
    }

    private void FinishMovement() {
        if (!IsNextActionMovementRelated()) {
            Actor.SetMovementAnimation(NpcAppearanceService.Animations.Idle);
        }
        CurrentAction.IsFinished = true;
    }

    private void AdvanceSimpleMovement(ScenarioNpcMovementAction action, TimeSpan delta) {
        var travelSpeed = PathMovementRuntime.ResolveSpeed(action);

        Actor.SetMovementMotion(travelSpeed);

        var currentRotation = Actor.GetRotation();
        var targetRotation = Actor.GetPosition().DirectionTo(action.TargetPosition);
        if (!RotationExtension.AlmostEqual(currentRotation, targetRotation)) {
            var rotationStep = NpcActor.TurningSpeed * (float)delta.TotalSeconds;
            var newRotation = RotationExtension.RotateToward(currentRotation, targetRotation, rotationStep);

            Actor.SetRotation(newRotation);
            return;
        }

        var currentPosition = Actor.GetPosition();
        var targetPosition = action.TargetPosition;
        var distanceStep = travelSpeed * (float)delta.TotalSeconds / Vector3.Distance(currentPosition, targetPosition);
        var newPosition = Vector3.Lerp(currentPosition, targetPosition, distanceStep);

        if (targetPosition.X == newPosition.X && targetPosition.Z == newPosition.Z) {
            Actor.SetPosition(action.TargetPosition);
            if (!IsNextActionMovementRelated()) {
                Actor.SetMovementAnimation(NpcAppearanceService.Animations.Idle);
            }

            CurrentAction.IsFinished = true;
        } else {
            Actor.SetPosition(newPosition);
        }
    }

    private void AdvanceRotation(ScenarioNpcRotationAction action, TimeSpan delta) {
        if (!CurrentAction.IsStarted) {
            Actor.SetMovementAnimation(NpcAppearanceService.Animations.Walking);
        }

        var rotationStep = NpcActor.TurningSpeed * (float)delta.TotalSeconds;
        var newRotation = RotationExtension.RotateToward(Actor.GetRotation(), action.TargetRotation, rotationStep);

        Actor.SetRotation(newRotation);

        if (RotationExtension.AlmostEqual(newRotation, action.TargetRotation)) {
            if (!IsNextActionMovementRelated()) {
                Actor.SetMovementAnimation(NpcAppearanceService.Animations.Idle);
            }
            CurrentAction.IsFinished = true;
        }
    }

    private void AdvanceProximityTrigger(ScenarioNpcActionProximityTrigger proximityTrigger, TimeSpan delta) {
        if (CurrentAction.IsPlayerInTriggerRadius) {
            CurrentAction.PendingProximityTrigger = null;
            return;
        }

        if (proximityTrigger.IsEndless)
            return;

        CurrentAction.ProximityTriggerWaitTime += (float)delta.TotalSeconds;
        if (CurrentAction.ProximityTriggerWaitTime > proximityTrigger.TimeLimit) {
            log.Debug($"[{Scenario.ScenarioInstance.AsHexString()}] [{CurrentScenarioSegment}] [{Identifier}:{Name}] Skipping action '{CurrentAction.Action}', the player did not come close");
            CurrentAction.IsFinished = true;
        }
    }

    private void AdvanceTime(TimeSpan delta) {
        if (CurrentAction.IsEndless)
            return;

        CurrentAction.CurrentDuration += (float)delta.TotalSeconds;
        if (CurrentAction.IsDurationExceeded)
            CurrentAction.IsFinished = true;
    }

    private ScenarioNpcActionExecution SetupNextAction() {

        var nextAction = GetNextAction();
        var execution = new ScenarioNpcActionExecution { Action = nextAction, PendingProximityTrigger = nextAction.FindModifier<ScenarioNpcActionProximityTrigger>() };
        if (execution.IsEmpty) {
            return execution;
        }

        switch (execution.Action) {
            case ScenarioNpcPathAction pathAction:
                execution.Pathfinder.Reset();

                var firstPoint = pathAction.Points.FirstOrDefault();
                if (firstPoint != null) {
                    // add the current actor position to the point iteration to not "warp" around
                    var pathPoints = pathAction.Points.Select(s => new PathSegmentPoint { Point = s.Point, Speed = PathMovementRuntime.ResolveSpeed(s) }).ToList();
                    pathPoints.Insert(0, new PathSegmentPoint { Point = Actor.GetPosition(), Speed = PathMovementRuntime.ResolveSpeed(firstPoint) });

                    execution.IsFinished = !execution.Pathfinder.Compile(pathPoints, pathAction.Tension, PathMovementIntegrationMode.CrossSingleBoundary);
                } else {
                    log.Warning($"[{Scenario.ScenarioInstance.AsHexString()}] [{CurrentScenarioSegment}] [{Identifier}:{Name}] Skipping path action without points");
                    execution.IsFinished = true;
                }

                break;

            case ScenarioNpcWaitingAction
                or ScenarioNpcTimelineAction
                or ScenarioNpcEmoteAction
                or ScenarioNpcIdleAction:
                execution.TargetDuration = execution.Action.Duration;
                break;
        }

        return execution;
    }
    private ScenarioNpcAction GetNextAction() {
        if (_scenarioActions.Count == 0) {
            // each sync closes a segment, so the segment of an action is the number of syncs before it plus one
            var segment = 1;
            foreach (var candidate in _actions) {
                if (segment == CurrentScenarioSegment)
                    _scenarioActions.Enqueue(candidate);
                if (candidate is ScenarioNpcSyncAction)
                    segment++;
            }
        }

        if (_scenarioActions.TryDequeue(out var action)) {
            return action;
        } else {
            return ScenarioNpcEmptyAction.Default;
        }
    }

    private bool IsNextActionMovementRelated() {

        if (_scenarioActions.TryPeek(out var nextAction) &&
            (nextAction is ScenarioNpcMovementAction
            || nextAction is ScenarioNpcPathAction
            || nextAction is ScenarioNpcRotationAction
            )) {
            return true;
        }

        return false;
    }
}

public sealed record ScenarioNpcRunBehavior(ScenarioTarget LookAt) {
    public static ScenarioNpcRunBehavior Default { get; } = new ScenarioNpcBehaviorData().ToRunBehavior();
}

public class ScenarioNpcActionExecution {
    public static ScenarioNpcActionExecution Default => new() { Action = ScenarioNpcEmptyAction.Default };

    public float TargetDuration { get; set; }
    public float CurrentDuration { get; set; }

    public bool IsDurationExceeded
        => TargetDuration > 0 && CurrentDuration > TargetDuration;
    public bool IsEndless
        => TargetDuration == 0;

    public bool IsStarted { get; set; } = false;
    public bool IsFinished { get; set; } = false;

    public ScenarioNpcActionProximityTrigger? PendingProximityTrigger { get; set; }
    public float ProximityTriggerWaitTime { get; set; }
    public bool IsPlayerInTriggerRadius { get; set; }

    public bool IsSync { get => Action is ScenarioNpcSyncAction && PendingProximityTrigger == null; }
    public bool IsEmpty { get => Action is ScenarioNpcEmptyAction; }

    public DateTime? LastTalkTime { get; set; }
    public bool IsPlayerInTalkRange { get; set; }
    public required ScenarioNpcAction Action { get; set; }

    public PathMovementRuntime Pathfinder { get; set; } = new PathMovementRuntime();

    public bool IsTalkDue(ScenarioNpcTalkData talk, bool hasPlayerArrived, DateTime now) {
        if (LastTalkTime is not { } lastTalkTime)
            return true;

        var isSilenceOver = now - lastTalkTime >= TimeSpan.FromSeconds(talk.RepeatInterval);
        return talk.Repeat switch {
            ScenarioTalkRepeat.WhilePlayerIsClose => isSilenceOver,
            ScenarioTalkRepeat.AfterPlayerReturns => isSilenceOver && hasPlayerArrived,
            ScenarioTalkRepeat.Once => false,
            _ => false,
        };
    }

}
