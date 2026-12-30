using ARealmRepopulated.Core.Files;
using ARealmRepopulated.Core.Json;
using ARealmRepopulated.Data.Characters;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace ARealmRepopulated.Core.Services.Characters;

public sealed record BrokenCharacterFile(string FilePath, string Error);

public class CharacterFileManager(IDalamudPluginInterface pluginInterface, IPluginLog log, IFramework framework) : IDisposable {
    private readonly FileSystemWatcherDebouncer _fileSystemWatcher = new();
    private readonly Dictionary<Guid, CharacterFile> _characters = [];
    private readonly List<BrokenCharacterFile> _brokenFiles = [];
    private readonly Lock _charactersLock = new();

    public delegate void CharacterChangedDelegate(Guid characterId);
    public event CharacterChangedDelegate? OnCharacterChanged;
    public event CharacterChangedDelegate? OnCharacterRemoved;

    public string CharacterPath => Path.Combine(pluginInterface.GetPluginConfigDirectory(), "Characters");

    public void StartMonitoring() {
        if (!Directory.Exists(CharacterPath))
            Directory.CreateDirectory(CharacterPath);

        _fileSystemWatcher.Path = CharacterPath;
        _fileSystemWatcher.Filter = "*.json";
        _fileSystemWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.LastWrite;
        _fileSystemWatcher.IncludeSubdirectories = false;
        _fileSystemWatcher.OnModified += FileSystemWatcher_Modified;

        using (_charactersLock.EnterScope()) {
            _characters.Clear();
            foreach (var filePath in Directory.GetFiles(CharacterPath, "*.json", SearchOption.TopDirectoryOnly)) {
                if (TryReadCharacterFile(filePath) is { } character)
                    _characters[character.Id] = new CharacterFile(filePath, character);
            }
        }

        _fileSystemWatcher.EnableRaisingEvents = true;
    }

    public List<CharacterData> GetCharacters() {
        using var _ = _charactersLock.EnterScope();
        return [.. _characters.Values.Select(c => c.Character)];
    }

    public List<BrokenCharacterFile> GetBrokenFiles() {
        using var _ = _charactersLock.EnterScope();
        return [.. _brokenFiles];
    }

    public bool Contains(Guid characterId) {
        using var _ = _charactersLock.EnterScope();
        return _characters.ContainsKey(characterId);
    }

    public CharacterData? GetCharacter(Guid characterId) {
        using var _ = _charactersLock.EnterScope();
        return _characters.TryGetValue(characterId, out var file) ? file.Character : null;
    }

    public void Save(CharacterData character) {
        character.Revision++;
        Write(character.Copy());
    }

    public void Adopt(CharacterData character) {
        var adopted = character.Copy();
        adopted.Group = GetCharacter(character.Id)?.Group ?? "";
        Write(adopted);
    }

    public void Remove(Guid characterId) {
        string? filePath;
        using (_charactersLock.EnterScope())
            filePath = _characters.TryGetValue(characterId, out var file) ? file.FilePath : null;

        if (filePath != null)
            RemoveFile(filePath);

        using (_charactersLock.EnterScope())
            _characters.Remove(characterId);

        OnCharacterRemoved?.Invoke(characterId);
    }

    public void RemoveFile(string filePath) {
        log.Info($"Removing character file '{filePath}'");
        if (File.Exists(filePath))
            File.Delete(filePath);
    }

    private void Write(CharacterData character) {
        string filePath;
        using (_charactersLock.EnterScope()) {
            filePath = _characters.TryGetValue(character.Id, out var existing) ? existing.FilePath : Path.Combine(CharacterPath, $"{character.Id}.json");
            _characters[character.Id] = new CharacterFile(filePath, character);
        }

        log.Info($"Storing character file '{filePath}'");
        File.WriteAllText(filePath, JsonSerializer.Serialize(character, JsonOptions.ArrpDefaults));
    }

    private CharacterData? TryReadCharacterFile(string filePath) {
        CharacterData? character = null;
        string? error = null;
        try {
            var fileInfo = new FileInfo(filePath);
            fileInfo.WaitForAccessibility();
            character = JsonSerializer.Deserialize<CharacterData>(File.ReadAllText(filePath), JsonOptions.CharacterFileDefaults)
                ?? throw new InvalidDataException("File is not a valid character data format");
        } catch (Exception ex) {
            log.Warning("Could not read character file {FileName}: {Error}", [Path.GetFileName(filePath), ex.Message]);
            error = ex.Message;
        }

        using var _ = _charactersLock.EnterScope();
        _brokenFiles.RemoveAll(f => f.FilePath.IsSamePath(filePath));
        if (error != null)
            _brokenFiles.Add(new BrokenCharacterFile(filePath, error));

        return character;
    }

    private void FileSystemWatcher_Modified(FileSystemEventArgs e) {
        if (!Path.GetExtension(e.FullPath).Equals(".json", StringComparison.OrdinalIgnoreCase))
            return;

        var character = File.Exists(e.FullPath) ? TryReadCharacterFile(e.FullPath) : null;

        List<Guid> removedIds;
        using (_charactersLock.EnterScope()) {
            removedIds = [.. _characters.Where(c => c.Value.FilePath.IsSamePath(e.FullPath) && c.Key != character?.Id).Select(c => c.Key)];
            removedIds.ForEach(id => _characters.Remove(id));

            if (!File.Exists(e.FullPath))
                _brokenFiles.RemoveAll(f => f.FilePath.IsSamePath(e.FullPath));

            if (character != null)
                _characters[character.Id] = new CharacterFile(e.FullPath, character);
        }

        framework.RunOnTick(() => {
            removedIds.ForEach(id => OnCharacterRemoved?.Invoke(id));
            if (character != null)
                OnCharacterChanged?.Invoke(character.Id);
        });
    }

    public void Dispose() {
        _fileSystemWatcher.EnableRaisingEvents = false;
        _fileSystemWatcher.OnModified -= FileSystemWatcher_Modified;
        _fileSystemWatcher.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed record CharacterFile(string FilePath, CharacterData Character);
}
