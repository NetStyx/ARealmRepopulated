using ARealmRepopulated.Configuration;
using ARealmRepopulated.Core.Files;
using ARealmRepopulated.Core.l10n;
using ARealmRepopulated.Core.Native;
using ARealmRepopulated.Core.Services.Characters;
using ARealmRepopulated.Core.Services.Npcs;
using ARealmRepopulated.Core.Services.Scenarios.Conditions;
using ARealmRepopulated.Data.Location;
using ARealmRepopulated.Data.Scenarios;
using ARealmRepopulated.Infrastructure;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using System.Threading;

namespace ARealmRepopulated.Core.Services.Scenarios;

public unsafe class ScenarioOrchestrator(
    IFramework framework,
    IPluginLog pluginLog,
    IObjectTable objectTable,
    IServiceProvider serviceProvider,
    INotificationManager notificationManager,
    ArrpTranslation loc,
    ScenarioFileManager fileManager,
    CharacterFileManager characterFileManager,
    CharacterLinkService characterLinkService,
    PluginConfig config,
    NpcServices npcServices,
    ArrpEventService eventService,
    ScenarioConditionService conditionService) : IDisposable {

    private readonly Lock _scenarioActionLock = new();
    private readonly IntervalTimer _proximityTimer = new(TimeSpan.FromSeconds(0.1));
    private readonly IntervalTimer _conditionTimer = new(TimeSpan.FromSeconds(1));

    public List<Orchestration> Orchestrations { get; private set; } = [];
    public IEnumerable<Orchestration> ActiveOrchestrations => Orchestrations.Where(o => o.IsActive);
    public event Action? OnOrchestrationStateChanged;
    public bool HasPendingChanges { get; private set; }

    private void NpcServices_ActorDestroyed(Character* chara) {
        using var lockScope = _scenarioActionLock.EnterScope();
        foreach (var orchestration in Orchestrations) {
            if (orchestration.Scenario is not { } scenario)
                continue;

            var removed = scenario.Npcs.RemoveAll(n => n.Actor.IsReleased || (Character*)n.Actor.Address == chara);
            if (removed > 0) {
                pluginLog.Verbose($"Character finalization in progress. Removing character {(nint)chara:X} from scenario");
            }
        }
    }

    private void EventService_OnTerritoryReady(LocationData territory) {
        if (config.AutoLoadScenarios) {
            Load(eventService.CurrentLocation);
        }
    }

    private void EventService_OnCutsceneStarted() {
        if (Orchestrations.Count == 0)
            return;

        pluginLog.Info("Cutscene started. Unloading scenarios to free resources.");
        Unload();
    }

    private void EventService_OnCutsceneEnded() {
        if (!config.AutoLoadScenarios)
            return;

        if (!eventService.IsTerritoryReady) {
            pluginLog.Info("Cutscene ended but territory is not ready. Deferring reload to territory handler.");
            return;
        }

        pluginLog.Info("Cutscene ended. Reloading scenarios.");
        Load(eventService.CurrentLocation);
    }

    private void ScenarioFileManager_ScenarioFileChanged(ScenarioFileData metaData) {
        if (config.AutoLoadScenarios) {
            LoadFile(metaData);
        } else if (metaData.MetaData.Enabled && eventService.CurrentLocation.IsInSameLocation(metaData.MetaData.Location)) {
            HasPendingChanges = true;
        }
    }

    private void ScenarioFileManager_ScenarioFileRemoved(ScenarioFileData metaData) {
        if (config.AutoLoadScenarios) {
            UnloadFile(metaData);
        } else if (Orchestrations.Any(o => o.FilePath.IsSamePath(metaData.FilePath))) {
            HasPendingChanges = true;
        }
    }

    private void CharacterFileManager_CharacterChanged(Guid characterId)
        => fileManager.GetScenarioFiles()
            .Where(f => !f.IsBroken && f.MetaData.CharacterIds.Contains(characterId))
            .ToList().ForEach(ScenarioFileManager_ScenarioFileChanged);

    private void Framework_Update(IFramework framework)
        => AdvanceScenarios(framework.UpdateDelta);

    private void Load(LocationData locationData) {
        Unload();
        HasPendingChanges = false;

        pluginLog.Info($"Loading scenarios for territory {locationData.TerritoryType}");
        fileManager.GetScenarioFilesByTerritory(locationData).ForEach(LoadFile);
    }

    private void UnloadFile(ScenarioFileData data) {
        var orchestration = Orchestrations.FirstOrDefault(o => o.FilePath.IsSamePath(data.FilePath));
        if (orchestration == null)
            return;

        using var lockScope = _scenarioActionLock.EnterScope();
        Deactivate(orchestration);
        Orchestrations.Remove(orchestration);
        OnOrchestrationStateChanged?.Invoke();
    }

    private void LoadFile(ScenarioFileData data) {

        UnloadFile(data);

        if (!data.MetaData.Enabled) {
            pluginLog.Debug("Skipping load of scenario {FileName}: Scenario file is disabled", [data.FileName]);
            return;
        }

        if (!eventService.CurrentLocation.IsInSameLocation(data.MetaData.Location)) {
            pluginLog.Debug("Skipping load of scenario {FileName}: Location does not match", [data.FileName]);
            return;
        }

        if (eventService.IsInCutscene) {
            pluginLog.Debug("Skipping load of scenario {FileName}: Cutscene is running", [data.FileName]);
            return;
        }

        if (!eventService.CanSpawnActors) {
            pluginLog.Debug("Skipping load of scenario {FileName}: Territory is not ready", [data.FileName]);
            return;
        }

        if (fileManager.LoadScenarioFile(data) is ScenarioData scenarioData) {

            if (scenarioData.Npcs.Count == 0) {
                pluginLog.Warning("Cannot load scenario {FileName}: No actors defined", [data.FileName]);
                return;
            }

            using var lockScope = _scenarioActionLock.EnterScope();

            if (scenarioData.Conditions.Count == 0) {
                pluginLog.Info("Registering scenario {FileName} without conditions", [data.FileName]);
            } else {
                pluginLog.Info("Registering scenario {FileName} with conditions [{Conditions}]",
                    [data.FileName, string.Join("; ", scenarioData.Conditions)]);
            }

            Orchestrations.Add(new Orchestration { FilePath = data.FilePath, FileName = data.FileName, Data = scenarioData, ConditionTracker = new ScenarioConditionTracker(scenarioData) });
            _conditionTimer.Trigger();
            OnOrchestrationStateChanged?.Invoke();
        }
    }

    private Scenario? ParseScenarioData(ScenarioData data) {

        var scenario = serviceProvider.GetRequiredService<Scenario>();
        scenario.IsLooping = data.Looping;
        scenario.DelayBetweenRuns = TimeSpan.FromSeconds(data.LoopDelay);

        foreach (var scenarioNpc in data.Npcs) {

            var definition = characterLinkService.ResolveDefinition(scenarioNpc);
            var spawnOptions = scenarioNpc.ToSpawnOptions(definition, (Character*)objectTable.LocalPlayer!.Address);
            if (!npcServices.TrySpawnNpc(spawnOptions, out var npc)) {
                // the actors spawned up until now are orphaned
                scenario.Npcs.ForEach(n => npcServices.DespawnNpc(n.Actor));
                return null;
            }

            var scenarioNpcObject = serviceProvider.GetRequiredService<ScenarioNpc>();
            scenarioNpcObject.Actor = npc;
            scenarioNpcObject.Identifier = scenarioNpc.Identifier;
            scenarioNpcObject.Name = definition.Name;
            scenarioNpcObject.Scenario = scenario;
            scenarioNpcObject.InitialBehavior = scenarioNpc.Behavior.ToRunBehavior();
            scenarioNpcObject.SetActions(scenarioNpc.Actions);

            npc.Draw();

            scenario.Npcs.Add(scenarioNpcObject);
        }
        return scenario;
    }

    private bool TryActivate(Orchestration orchestration) {

        var spawnedActorCount = Orchestrations.Sum(o => o.Scenario?.Npcs.Count ?? 0);
        if (spawnedActorCount + orchestration.Data.Npcs.Count > config.ActorSoftLimit) {
            pluginLog.Warning("Cannot spawn scenario {FileName}: would exceed NPC limit ({Current}+{Required}/{Max})", [orchestration.FileName, spawnedActorCount, orchestration.Data.Npcs.Count, config.ActorSoftLimit]);
            return false;
        }

        var objectTableActorCount = objectTable.ClientObjects.Count();
        if (objectTableActorCount + orchestration.Data.Npcs.Count > config.ActorHardLimit) {
            pluginLog.Warning("Cannot spawn scenario {FileName}: would exceed game object limit ({Current}+{Required}/{Max})", [orchestration.FileName, objectTableActorCount, orchestration.Data.Npcs.Count, config.ActorHardLimit]);
            return false;
        }

        if (ParseScenarioData(orchestration.Data) is not Scenario scenarioInstance) {
            pluginLog.Warning("Cannot spawn scenario {FileName}: Could not spawn all actors", [orchestration.FileName]);
            return false;
        }

        scenarioInstance.Statistics.OnLoopingTooFast += () => {
            pluginLog.Warning("Scenario {FileName} runs average {MeanRunTime:0.000} seconds.", [orchestration.FileName, scenarioInstance.Statistics.AverageRunTime.TotalSeconds]);
            notificationManager.AddNotification(new Notification {
                Type = NotificationType.Warning,
                Content = loc["Notification_Scenario_LoopingTooFast", orchestration.Data.Title]
            });
        };

        orchestration.Scenario = scenarioInstance;
        pluginLog.Info("Created orchestration instance {InstanceName} for scenario {FileName}", [scenarioInstance.ScenarioInstance.AsHexString(), orchestration.FileName]);
        return true;
    }

    private void Deactivate(Orchestration orchestration) {
        if (orchestration.Scenario is not { } scenario)
            return;

        for (var i = scenario.Npcs.Count - 1; i >= 0; i--) {
            var npc = scenario.Npcs[i];
            scenario.Npcs.Remove(npc);
            npcServices.DespawnNpc(npc.Actor);
        }
        orchestration.Scenario = null;
    }

    private void AdvanceScenarios(TimeSpan time) {
        if (objectTable.LocalPlayer == null)
            return;

        using var lockScope = _scenarioActionLock.EnterScope();

        var removableList = new List<Orchestration>();
        var stateChanged = false;

        if (_proximityTimer.Tick(time))
            ActiveOrchestrations.ToList().ForEach(s => s.Scenario!.Proximity());

        if (_conditionTimer.Tick(time)) {
            var snapshot = conditionService.TakeSnapshot();
            foreach (var orchestration in Orchestrations) {

                orchestration.ConditionTracker.Evaluate(snapshot);
                if (!orchestration.ConditionTracker.AreConditionsMet) {
                    stateChanged |= orchestration.HasPlayed;
                    orchestration.HasPlayed = false;
                    continue;
                }

                if (!orchestration.IsActive && orchestration.CanStart && TryActivate(orchestration))
                    stateChanged = true;
            }
        }

        foreach (var orchestration in Orchestrations) {
            orchestration.ConditionTracker.Tick(time);

            // the scenario file was loaded, but the conditions are not met yet
            if (orchestration.Scenario is not { } scenario)
                continue;

            // Npc-less scenarios can happen if all NPCs were removed due to character destruction.
            if (scenario.Npcs.Count == 0) {
                removableList.Add(orchestration);
                continue;
            }

            var runState = scenario.IsWaitingEndlessly ? ScenarioRunState.WaitingEndlessly : ScenarioRunState.Running;
            if (scenario.IsEnding || orchestration.ConditionTracker.ShouldEnd(runState)) {
                if (!scenario.IsEnding) {
                    pluginLog.Debug("Conditions no longer met during the run. Fading out actors of orchestration instance {InstanceName}", [scenario.ScenarioInstance.AsHexString()]);
                    scenario.IsEnding = true;
                }

                if (scenario.FadeOut()) {
                    Deactivate(orchestration);
                    stateChanged = true;
                }
                continue;
            }

            // if the scenario is running, we advance it.
            if (!scenario.IsFinished) {
                scenario.Advance(time);
                continue;
            }

            // the run is finished and the scenario is not looping, so we unload it.
            if (!scenario.IsLooping) {
                pluginLog.Debug("Scenario finished and not looping. Despawning actors of orchestration instance {InstanceName}", [scenario.ScenarioInstance.AsHexString()]);
                Deactivate(orchestration);
                orchestration.HasPlayed = true;
                stateChanged = true;
                continue;
            }

            // the scenario is looping, so we check if the conditions are still met before we start a new run.
            if (orchestration.ConditionTracker.ShouldEnd(ScenarioRunState.Finished)) {
                pluginLog.Debug("Conditions no longer met. Despawning actors of orchestration instance {InstanceName}", [scenario.ScenarioInstance.AsHexString()]);
                Deactivate(orchestration);
                stateChanged = true;
                continue;
            }

            // the scenario is looping and the conditions are still met, so we wait for the next run.
            scenario.WaitForNextRun(time);
        }

        if (removableList.Count > 0) {
            removableList.ForEach(r => {
                Deactivate(r);
                Orchestrations.Remove(r);
            });
            stateChanged = true;
        }

        if (stateChanged) {
            OnOrchestrationStateChanged?.Invoke();
        }
    }

    public void Unload() {
        if (Orchestrations.Count == 0)
            return;

        pluginLog.Info("Unloading current scenarios");

        using var lockScope = _scenarioActionLock.EnterScope();
        Orchestrations.ForEach(Deactivate);
        Orchestrations.Clear();
        OnOrchestrationStateChanged?.Invoke();
    }

    public void Reload() {
        fileManager.ScanScenarioFiles(raiseEvents: false);
        Load(eventService.CurrentLocation);
    }

    public void Initialize() {
        npcServices.OnActorDestroyed += NpcServices_ActorDestroyed;
        eventService.OnTerritoryLoadFinished += EventService_OnTerritoryReady;
        eventService.OnCutsceneStarted += EventService_OnCutsceneStarted;
        eventService.OnCutsceneEnded += EventService_OnCutsceneEnded;
        framework.Update += Framework_Update;
        fileManager.OnScenarioFileChanged += ScenarioFileManager_ScenarioFileChanged;
        fileManager.OnScenarioFileRemoved += ScenarioFileManager_ScenarioFileRemoved;
        characterFileManager.OnCharacterChanged += CharacterFileManager_CharacterChanged;
        characterFileManager.OnCharacterRemoved += CharacterFileManager_CharacterChanged;
    }

    public void Dispose() {
        npcServices.OnActorDestroyed -= NpcServices_ActorDestroyed;
        eventService.OnTerritoryLoadFinished -= EventService_OnTerritoryReady;
        eventService.OnCutsceneStarted -= EventService_OnCutsceneStarted;
        eventService.OnCutsceneEnded -= EventService_OnCutsceneEnded;
        framework.Update -= Framework_Update;
        fileManager.OnScenarioFileRemoved -= ScenarioFileManager_ScenarioFileRemoved;
        fileManager.OnScenarioFileChanged -= ScenarioFileManager_ScenarioFileChanged;
        characterFileManager.OnCharacterChanged -= CharacterFileManager_CharacterChanged;
        characterFileManager.OnCharacterRemoved -= CharacterFileManager_CharacterChanged;

        GC.SuppressFinalize(this);
        Unload();
    }
}

public class Orchestration {
    public required string FilePath { get; set; }
    public required string FileName { get; set; }
    public required ScenarioData Data { get; set; }
    public Scenario? Scenario { get; set; }

    public bool IsActive => Scenario != null;
    public bool CanStart => !HasPlayed && ConditionTracker.AreConditionsMet;
    public bool HasPlayed { get; set; }

    public required ScenarioConditionTracker ConditionTracker { get; init; }
}

public static unsafe class ScenarioManagerExtensions {
    public static ScenarioNpc? GetScenarioNpcByAddress(this ScenarioOrchestrator manager, Character* actor) {
        return manager.ActiveOrchestrations.SelectMany(o => o.Scenario!.Npcs).FirstOrDefault(n => (BattleChara*)n.Actor.Address == actor);
    }
}

public enum ScenarioRunState {
    Running,
    WaitingEndlessly,
    Finished
}
