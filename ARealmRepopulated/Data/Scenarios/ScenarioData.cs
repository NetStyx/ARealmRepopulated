using ARealmRepopulated.Core.Native;
using ARealmRepopulated.Core.Services.Scenarios;
using ARealmRepopulated.Data.Appearance;
using ARealmRepopulated.Data.Characters;
using FFXIVClientStructs.FFXIV.Common.Math;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ARealmRepopulated.Data.Scenarios;

public class ScenarioData : IScenarioMetaData {
    public int Version { get; set; } = ScenarioMigrator.CurrentScenarioVersion;
    public bool Enabled { get; set; } = true;
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";

    [DefaultValue("")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string Group { get; set; } = "";

    public ScenarioLocation Location { get; set; } = new();
    public List<ScenarioNpcData> Npcs { get; set; } = [];

    public bool Looping { get; set; } = true;
    public float LoopDelay { get; set; } = 0f;
    public ScenarioEndBehavior EndBehavior { get; set; } = ScenarioEndBehavior.AfterRun;

    public List<ScenarioCondition> Conditions { get; set; } = [];
}

public class ScenarioExportData {
    public ScenarioData Scenario { get; set; } = new();
    public List<CharacterData> Characters { get; set; } = [];
}

public class ScenarioFileMetaData : IScenarioMetaData {
    public int Version { get; set; } = 1;
    public bool Enabled { get; set; } = true;
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Group { get; set; } = "";
    public ScenarioLocation Location { get; set; } = new();
    public List<ScenarioFileNpcMetaData> Npcs { get; set; } = [];

    [JsonIgnore]
    public IEnumerable<Guid> CharacterIds => Npcs.Select(n => n.CharacterId).OfType<Guid>();
}

public class ScenarioFileNpcMetaData {
    public Guid? CharacterId { get; set; }
}

public class ScenarioLocation {
    public uint Territory { get; set; }
    public uint Server { get; set; }
    public uint HousingDivision { get; set; }
    public int HousingWard { get; set; }
    public int HousingPlot { get; set; }
}

public interface IScenarioMetaData {
    int Version { get; }
    string Title { get; }
    string Description { get; }
    string Group { get; }
    ScenarioLocation Location { get; }
    bool Enabled { get; }
}

public class ScenarioNpcData : ICharacterDefinition {
    public string Identifier { get; set; } = NewIdentifier();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CharacterId { get; set; }

    public string Name { get; set; } = "";
    public NpcNameDisplay DisplayNameSetting { get; set; } = NpcNameDisplay.Never;
    public NpcAppearanceData Appearance { get; set; } = NpcAppearanceData.Default;
    public Vector3 Position { get; set; }
    public bool SnapToSurface { get; set; } = true;
    public float Rotation { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Vector3 DrawOffset { get; set; }

    public List<ScenarioNpcAction> Actions { get; set; } = [];
    public ScenarioNpcBehaviorData Behavior { get; set; } = new();
    public Dictionary<string, string> AdditionalData { get; set; } = new();

    public void RenewIdentifier()
        => Identifier = NewIdentifier();

    private static string NewIdentifier()
        => Guid.NewGuid().AsHexString();
}

public class ScenarioNpcBehaviorData {
    public bool TrackPlayer { get; set; } = true;
}

public enum ScenarioTargetKind {
    None,
    Player,
    Actor
}

public record ScenarioTarget {
    public required ScenarioTargetKind Kind { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ActorIdentifier { get; init; }
}

// Optional parts that can be attached to an action
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$modifier")]
[JsonDerivedType(typeof(ScenarioNpcActionBehavior), typeDiscriminator: "Behavior")]
[JsonDerivedType(typeof(ScenarioNpcActionProximityTrigger), typeDiscriminator: "ProximityTrigger")]
public abstract class ScenarioNpcActionModifier { }

public class ScenarioNpcActionBehavior : ScenarioNpcActionModifier {
    public ScenarioTarget LookAt { get; set; } = new() { Kind = ScenarioTargetKind.None };

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OverrideDefault { get; set; }
}

public class ScenarioNpcActionProximityTrigger : ScenarioNpcActionModifier {
    public ScenarioProximityTriggerMode Mode { get; set; } = ScenarioProximityTriggerMode.Endless;
    public float Radius { get; set; } = 5f;
    public float TimeLimit { get; set; } = 5f;

    [JsonIgnore]
    public bool IsEndless => Mode == ScenarioProximityTriggerMode.Endless;
}

public enum ScenarioProximityTriggerMode {
    Endless,
    SkipAfterTimeLimit
}

// The line an actor says in a chat bubble while an action runs, an empty text means no line
public class ScenarioNpcTalkData {
    public string Text { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ScenarioTalkRepeat Repeat { get; set; } = ScenarioTalkRepeat.WhilePlayerIsClose;

    // seconds of silence after each line, used by every mode but Once
    [DefaultValue(15f)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float RepeatInterval { get; set; } = 15f;
}

public enum ScenarioTalkRepeat {
    WhilePlayerIsClose,
    AfterPlayerReturns,
    Once
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$action")]
[JsonDerivedType(typeof(ScenarioNpcSpawnAction), typeDiscriminator: "Spawn")]
[JsonDerivedType(typeof(ScenarioNpcDespawnAction), typeDiscriminator: "Despawn")]
[JsonDerivedType(typeof(ScenarioNpcWaitingAction), typeDiscriminator: "Waiting")]
[JsonDerivedType(typeof(ScenarioNpcMovementAction), typeDiscriminator: "Movement")]
[JsonDerivedType(typeof(ScenarioNpcPathAction), typeDiscriminator: "Path")]
[JsonDerivedType(typeof(ScenarioNpcRotationAction), typeDiscriminator: "Rotation")]
[JsonDerivedType(typeof(ScenarioNpcEmoteAction), typeDiscriminator: "Emote")]
[JsonDerivedType(typeof(ScenarioNpcIdleAction), typeDiscriminator: "Idle")]
[JsonDerivedType(typeof(ScenarioNpcSyncAction), typeDiscriminator: "Sync")]
[JsonDerivedType(typeof(ScenarioNpcTimelineAction), typeDiscriminator: "Timeline")]
public abstract class ScenarioNpcAction {
    [DefaultValue(true)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Enabled { get; set; } = true;

    public ScenarioNpcTalkData Talk { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Duration { get; set; } = 0f;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<ScenarioNpcActionModifier> Modifiers { get; set; } = [];

    [JsonIgnore]
    public virtual bool CanHaveTalk => true;
    [JsonIgnore]
    public virtual bool CanHaveModifiers => true;
    [JsonIgnore]
    public virtual bool CanHaveDuration => true;
    [JsonIgnore]
    public virtual bool RequiresReadyActor => false;

    public T? FindModifier<T>() where T : ScenarioNpcActionModifier
        => Modifiers.OfType<T>().FirstOrDefault();
}

public enum ScenarioEndBehavior {
    AfterRun,
    Immediately,
    Never
}

public enum NpcNameDisplay {
    Never,
    GameDefault,
    Always
}

public enum NpcSpeed {
    Walking, // = 2.5f
    Running, // = 6.3f
    Sprinting, // = 9.45f
    Custom // use CustomSpeed
}

public interface INpcSpeedSelection {
    NpcSpeed Speed { get; set; }
    float CustomSpeed { get; set; }
}

public class ScenarioNpcWaitingAction : ScenarioNpcAction {
    // do nothing
    public override string ToString() => $"Waiting [Duration: {Duration}]";
}

public class ScenarioNpcSpawnAction : ScenarioNpcAction {
    [JsonIgnore]
    public override bool CanHaveTalk => false;
    [JsonIgnore]
    public override bool CanHaveDuration => false;
    [JsonIgnore]
    public override bool CanHaveModifiers => false;

    public override string ToString() => "Spawn";
}

public class ScenarioNpcDespawnAction : ScenarioNpcAction {
    [JsonIgnore]
    public override bool CanHaveTalk => false;
    [JsonIgnore]
    public override bool CanHaveDuration => false;
    [JsonIgnore]
    public override bool CanHaveModifiers => false;

    public override string ToString() => "Despawn";
}

public class ScenarioNpcMovementAction : ScenarioNpcAction, INpcSpeedSelection {
    public Vector3 TargetPosition { get; set; }
    public NpcSpeed Speed { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float CustomSpeed { get; set; } = 0f;

    public override string ToString() => $"Move [Duration: {Duration}; Speed: {Speed}; CustomSpeed: {CustomSpeed}; Target: {TargetPosition}]";
}

public class ScenarioNpcPathAction() : ScenarioNpcAction {
    public float Tension { get; set; } = 0.3f;
    public List<PathMovementPoint> Points { get; set; } = [];

    public override string ToString()
        => $"Path [Duration: {Duration}; Tension: {Tension}, Points: {Points.Count}]";
}

public class PathMovementPoint : INpcSpeedSelection {
    public Vector3 Point { get; set; }
    public NpcSpeed Speed { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float CustomSpeed { get; set; } = 0f;
}

public class ScenarioNpcRotationAction : ScenarioNpcAction {
    public float TargetRotation { get; set; }
    public override string ToString() => $"Rotate [Duration: {Duration}; Angle: {TargetRotation}]";
}

public class ScenarioNpcEmoteAction : ScenarioNpcAction {
    public ushort Emote { get; set; }
    public bool Loop { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool StayInEmotePose { get; set; } = false;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool InteractWithLayout { get; set; } = false;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public byte PoseState { get; set; } = 0;

    public ScenarioTarget Target { get; set; } = new() { Kind = ScenarioTargetKind.None };

    [JsonIgnore]
    public override bool RequiresReadyActor => true;

    public override string ToString() => $"Emote [ID: {Emote}; Duration: {Duration}; Loop: {Loop}; StayInEmotePose: {StayInEmotePose}; PoseState: {PoseState}]";
}

public class ScenarioNpcIdleAction : ScenarioNpcAction {

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public byte PoseState { get; set; } = 0;

    [JsonIgnore]
    public override bool CanHaveTalk => false;
    [JsonIgnore]
    public override bool RequiresReadyActor => PoseState > 0;

    public override string ToString() => $"Idle [Duration: {Duration}; PoseState: {PoseState}]";
}

public class ScenarioNpcTimelineAction : ScenarioNpcAction {
    public List<TimelineActionSlot> ActionSlots { get; set; } = [];

    [JsonIgnore]
    public override bool RequiresReadyActor => true;

    public override string ToString() => $"Timeline [ID: {string.Join(",", ActionSlots.Select(x => x.TimelineId.ToString()))}; Duration: {Duration}]";
}

public class TimelineActionSlot {
    public ushort TimelineId { get; set; } = 0;

    [DefaultValue(true)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool WaitUntilFinished { get; set; } = true;
}

public class ScenarioNpcSyncAction : ScenarioNpcAction {
    [JsonIgnore]
    public override bool CanHaveTalk => false;
    [JsonIgnore]
    public override bool CanHaveDuration => false;

    public override string ToString() => $"Sync";
}

public class ScenarioNpcEmptyAction : ScenarioNpcAction {
    // Used when no further action could be determined
    public static ScenarioNpcEmptyAction Default { get; } = new ScenarioNpcEmptyAction();

    [JsonIgnore]
    public override bool CanHaveTalk => false;
    [JsonIgnore]
    public override bool CanHaveDuration => false;
    [JsonIgnore]
    public override bool CanHaveModifiers => false;

    public override string ToString() => $"Empty";
}

