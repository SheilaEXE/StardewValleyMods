using StardewModdingAPI;
using StardewValley;
using System.Text.Json;

namespace FashionSenseWardrobeManager;

internal sealed class ScheduleBackupManager
{
    private const string IndexKey = "schedule-backup-index";
    private readonly IDataHelper _data;
    private readonly IMonitor _monitor;
    private string? _settingsSaveId;
    private ScheduleBackupSettings _settings = new();

    public ScheduleBackupManager(IDataHelper data, IMonitor monitor)
    {
        _data = data;
        _monitor = monitor;
    }

    public string CurrentSaveId => $"{Constants.SaveFolderName}-{Game1.player.UniqueMultiplayerID}";
    public string CurrentSaveName => $"{Game1.player.Name} ({Constants.SaveFolderName})";

    public bool AutomaticEnabled
    {
        get
        {
            string id = CurrentSaveId;
            if (_settingsSaveId != id)
            {
                _settings = _data.ReadGlobalData<ScheduleBackupSettings>($"schedule-backup-settings-{id}") ?? new();
                _settingsSaveId = id;
            }
            return _settings.AutomaticEnabled;
        }
        set
        {
            _ = AutomaticEnabled;
            ScheduleBackupSettings next = new() { AutomaticEnabled = value };
            _data.WriteGlobalData($"schedule-backup-settings-{CurrentSaveId}", next);
            _settings = next;
        }
    }

    public bool Write(string revision, List<OutfitScheduleRule> rules, bool manual)
    {
        try
        {
            string id = CurrentSaveId;
            string slot = manual ? "manual" : "automatic";
            ScheduleBackup snapshot = new()
            {
                SaveId = id,
                SaveName = CurrentSaveName,
                Slot = slot,
                Revision = revision,
                UpdatedUtc = DateTime.UtcNow,
                Rules = JsonSerializer.Deserialize<List<OutfitScheduleRule>>(JsonSerializer.Serialize(rules)) ?? new()
            };
            _data.WriteGlobalData(Key(id, slot), snapshot);

            ScheduleBackupIndex index = _data.ReadGlobalData<ScheduleBackupIndex>(IndexKey) ?? new();
            if (!index.SaveIds.Contains(id, StringComparer.Ordinal))
            {
                index.SaveIds.Add(id);
                _data.WriteGlobalData(IndexKey, index);
            }
            return true;
        }
        catch (Exception ex)
        {
            _monitor.Log($"Could not write schedule backup: {ex}", LogLevel.Error);
            return false;
        }
    }

    public ScheduleBackup? ReadCurrentAutomatic() => Read(CurrentSaveId, "automatic");

    public List<ScheduleBackup> ListBackups()
    {
        ScheduleBackupIndex index = _data.ReadGlobalData<ScheduleBackupIndex>(IndexKey) ?? new();
        List<ScheduleBackup> result = new();
        foreach (string id in index.SaveIds.Distinct(StringComparer.Ordinal))
        {
            // A manual export replaces the previous one for this save. The automatic
            // snapshot stays separate for crash recovery, but should not appear as
            // another export of the same save in the import picker.
            ScheduleBackup? backup = Read(id, "manual") ?? Read(id, "automatic");
            if (backup is not null)
                result.Add(backup);
        }
        return result.OrderByDescending(backup => backup.UpdatedUtc).ToList();
    }

    private ScheduleBackup? Read(string id, string slot)
    {
        try
        {
            return _data.ReadGlobalData<ScheduleBackup>(Key(id, slot));
        }
        catch (Exception ex)
        {
            _monitor.Log($"Could not read schedule backup for '{id}': {ex}", LogLevel.Warn);
            return null;
        }
    }

    private static string Key(string id, string slot) => $"schedule-backup-{id}-{slot}";
}

internal sealed class ScheduleBackupIndex
{
    public List<string> SaveIds { get; set; } = new();
}

internal sealed class ScheduleBackupSettings
{
    public bool AutomaticEnabled { get; set; } = true;
}

internal sealed class ScheduleBackup
{
    public string SaveId { get; set; } = string.Empty;
    public string SaveName { get; set; } = string.Empty;
    public string Slot { get; set; } = string.Empty;
    public string Revision { get; set; } = string.Empty;
    public DateTime UpdatedUtc { get; set; }
    public List<OutfitScheduleRule> Rules { get; set; } = new();
}
