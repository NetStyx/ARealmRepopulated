using ARealmRepopulated.Core.Services.Scenarios;
using ARealmRepopulated.Data.Characters;
using ARealmRepopulated.Data.Scenarios;
using System.IO;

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
            var scenario = scenarioFileManager.LoadScenarioFile(file)
                ?? throw new IOException($"The scenario file '{file.FilePath}' could not be read.");

            scenario.Npcs.Where(n => n.CharacterId == characterId).ToList().ForEach(n => n.CharacterId = null);
            scenarioFileManager.StoreScenarioFile(scenario, file.FilePath);
        }

        characterFileManager.Remove(characterId);
        OnCharacterDeleted?.Invoke(characterId);
    }

    public bool Import(string exportString) {
        if (string.IsNullOrWhiteSpace(exportString) || scenarioFileManager.DecodeExportString(exportString) is not { } imported)
            return false;

        foreach (var character in imported.Characters.Where(c => c.ReplacesLocal(characterFileManager.GetCharacter(c.Id))))
            characterFileManager.Adopt(character);

        scenarioFileManager.ApplyCharacters(imported.Scenario, imported.Scenario.Title);
        scenarioFileManager.StoreScenarioFile(imported.Scenario);
        return true;
    }

    public string? Export(ScenarioFileData file) {
        if (scenarioFileManager.LoadScenarioFile(file) is not { } scenario)
            return null;

        var characters = scenario.Npcs
            .Select(n => n.CharacterId).OfType<Guid>().Distinct()
            .Select(characterFileManager.GetCharacter).OfType<CharacterData>()
            .Select(c => {
                var exported = c.Copy();
                exported.Group = "";
                return exported;
            })
            .ToList();

        return ScenarioFileManager.EncodeExportString(new ScenarioExportData { Scenario = scenario, Characters = characters });
    }
}
