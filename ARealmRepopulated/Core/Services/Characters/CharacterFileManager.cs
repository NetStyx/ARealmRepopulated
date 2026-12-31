using ARealmRepopulated.Core.Files;
using ARealmRepopulated.Core.Json;
using ARealmRepopulated.Data.Characters;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace ARealmRepopulated.Core.Services.Characters;

public sealed record CharacterFileData(string FileName, string FilePath, CharacterData Character, string? Error = null) {
    public bool IsBroken => Error != null;
}

public class CharacterFileManager(IDalamudPluginInterface pluginInterface, IPluginLog log, IFramework framework) : IDisposable {
    private readonly FileSystemWatcherDebouncer _fileSystemWatcher = new();
    private readonly List<CharacterFileData> _characterFiles = [];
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
            _characterFiles.Clear();
            foreach (var filePath in Directory.GetFiles(CharacterPath, "*.json", SearchOption.TopDirectoryOnly).OrderDescending(StringComparer.OrdinalIgnoreCase))
                TryReadCharacterFile(filePath, raiseEvents: false);
        }

        _fileSystemWatcher.EnableRaisingEvents = true;
    }

    public List<CharacterFileData> GetCharacterFiles() {
        using var _ = _charactersLock.EnterScope();
        return [.. _characterFiles];
    }

    public List<CharacterData> GetCharacters() {
        using var _ = _charactersLock.EnterScope();
        return [.. _characterFiles.Where(f => !f.IsBroken).Select(f => f.Character)];
    }

    public bool Contains(Guid characterId) {
        using var _ = _charactersLock.EnterScope();
        return _characterFiles.Any(f => f.Character.Id == characterId);
    }

    public CharacterData? GetCharacter(Guid characterId) {
        using var _ = _charactersLock.EnterScope();
        return _characterFiles.FirstOrDefault(f => f.Character.Id == characterId)?.Character;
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

    public bool RemoveCharacter(CharacterFileData file) {
        log.Info($"Removing character file '{file.FilePath}'");
        try {
            if (File.Exists(file.FilePath)) {
                File.Delete(file.FilePath);
            }
        } catch (Exception ex) {
            log.Warning(ex, "Failed to delete character file '{File}'", [file.FileName]);
            return false;
        }

        RemoveFileEntry(file.FilePath);
        return true;
    }

    private void Write(CharacterData character) {
        using var _ = _charactersLock.EnterScope();
        var filePath = _characterFiles.FirstOrDefault(f => f.Character.Id == character.Id)?.FilePath ?? Path.Combine(CharacterPath, $"{character.Id}.json");
        UpdateFileEntry(new CharacterFileData(Path.GetFileName(filePath), filePath, character), raiseEvents: false);

        log.Info($"Storing character file '{filePath}'");
        File.WriteAllText(filePath, JsonSerializer.Serialize(character, JsonOptions.ArrpDefaults));
    }

    private void TryReadCharacterFile(string filePath, bool raiseEvents) {
        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Exists) {
            fileInfo.WaitForAccessibility();
            fileInfo.Refresh();
        }

        using var _ = _charactersLock.EnterScope();
        if (!fileInfo.Exists) {
            RemoveFileEntry(filePath);
            return;
        }

        var file = ReadCharacterFile(filePath);
        var otherFile = _characterFiles.FirstOrDefault(f => f.Character.Id == file.Character.Id && !f.FilePath.IsSamePath(filePath));

        // The other file is read again: after a rename, the entry of its old path can still be in the list.
        if (otherFile != null && ReadCharacterFile(otherFile.FilePath).Character.Id == file.Character.Id) {
            log.Warning("Character file '{FileName}' contains the same character as '{OtherFileName}'", [file.FileName, otherFile.FileName]);
            RemoveFileEntry(filePath);
            RemoveCharacter(file);
            return;
        }

        UpdateFileEntry(file, raiseEvents);
    }

    private CharacterFileData ReadCharacterFile(string filePath) {
        var fileInfo = new FileInfo(filePath);
        try {
            var character = JsonSerializer.Deserialize<CharacterData>(File.ReadAllText(filePath), JsonOptions.CharacterFileDefaults)
                ?? throw new InvalidDataException("File is not a valid character data format");
            return new CharacterFileData(fileInfo.Name, filePath, character);
        } catch (Exception ex) {
            log.Warning("Could not read character file {FileName}: {Error}", [fileInfo.Name, ex.Message]);
            return new CharacterFileData(fileInfo.Name, filePath, new CharacterData(), ex.Message);
        }
    }

    private void UpdateFileEntry(CharacterFileData file, bool raiseEvents) {
        using var _ = _charactersLock.EnterScope();
        var previousFile = _characterFiles.FirstOrDefault(f => f.FilePath.IsSamePath(file.FilePath));

        // An entry with the same id and another path is outdated, for example after a rename.
        _characterFiles.RemoveAll(f => f.FilePath.IsSamePath(file.FilePath) || f.Character.Id == file.Character.Id);
        _characterFiles.Add(file);

        if (!raiseEvents)
            return;

        framework.RunOnTick(() => {
            // Both events reload the scenarios using the character, so an edit raises only the second one.
            if (previousFile is { IsBroken: false } && previousFile.Character.Id != file.Character.Id)
                OnCharacterRemoved?.Invoke(previousFile.Character.Id);

            if (!file.IsBroken)
                OnCharacterChanged?.Invoke(file.Character.Id);
        });
    }

    private void RemoveFileEntry(string filePath) {
        using var _ = _charactersLock.EnterScope();
        if (_characterFiles.FirstOrDefault(f => f.FilePath.IsSamePath(filePath)) is not { } file)
            return;

        _characterFiles.Remove(file);
        if (!file.IsBroken)
            framework.RunOnTick(() => OnCharacterRemoved?.Invoke(file.Character.Id));
    }

    private void FileSystemWatcher_Modified(FileSystemEventArgs e) {
        if (Path.GetExtension(e.FullPath).Equals(".json", StringComparison.OrdinalIgnoreCase))
            TryReadCharacterFile(e.FullPath, raiseEvents: true);
    }

    public void Dispose() {
        _fileSystemWatcher.EnableRaisingEvents = false;
        _fileSystemWatcher.OnModified -= FileSystemWatcher_Modified;
        _fileSystemWatcher.Dispose();
        GC.SuppressFinalize(this);
    }
}
