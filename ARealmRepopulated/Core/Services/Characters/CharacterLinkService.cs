using ARealmRepopulated.Core.Services.Scenarios;
using ARealmRepopulated.Data.Characters;
using ARealmRepopulated.Data.Scenarios;

namespace ARealmRepopulated.Core.Services.Characters;

/// <summary>
/// Owns the rules that span characters and the scenarios linking to them.
/// </summary>
public class CharacterLinkService(ScenarioFileManager scenarioFileManager, CharacterFileManager characterFileManager) {
    private readonly CharacterData _missingCharacterTemplate = new();

    public delegate void CharacterDeletedDelegate(Guid characterId);
    public event CharacterDeletedDelegate? OnCharacterDeleted;

    public ICharacterDefinition ResolveDefinition(ScenarioNpcData npc)
        => npc.CharacterId is { } id && !characterFileManager.Contains(id) ? _missingCharacterTemplate.Copy() : npc;

    public void Delete(Guid characterId) {
        // Loading applies the character, so storing the unlinked scenario keeps its look in the actors.
        foreach (var file in scenarioFileManager.GetScenarioFiles().Where(f => f.MetaData.CharacterIds.Contains(characterId))) {
            if (scenarioFileManager.LoadScenarioFile(file) is not { } scenario)
                continue;

            scenario.Npcs.Where(n => n.CharacterId == characterId).ToList().ForEach(n => n.CharacterId = null);
            scenarioFileManager.StoreScenarioFile(scenario, file.FilePath);
        }

        OnCharacterDeleted?.Invoke(characterId);
        characterFileManager.Remove(characterId);
    }
}
