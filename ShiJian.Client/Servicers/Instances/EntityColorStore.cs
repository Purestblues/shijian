using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Media;
using ShiJian.Client.Servicers.Interfaces;

namespace ShiJian.Client.Servicers.Instances;

/// <summary>
/// 持久化存储用户为单个 App / 网站手动指定的代表色（entity_colors.json）。
/// </summary>
public sealed class EntityColorStore : IEntityColorStore
{
    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly Dictionary<string, string> _overrides = new(StringComparer.OrdinalIgnoreCase);

    public EntityColorStore()
        : this(GetDefaultFilePath())
    {
    }

    internal EntityColorStore(string customFilePath)
    {
        _filePath = customFilePath;
        LoadFromDisk();
    }

    public event Action<string, string?>? ColorChanged;

    private static string GetDefaultFilePath()
    {
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ShiJian",
                "entity_colors.json");
        }

        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "entity_colors.json");
    }

    public IReadOnlyDictionary<string, string> GetOverridesSnapshot()
    {
        lock (_lock)
        {
            return new Dictionary<string, string>(_overrides, StringComparer.OrdinalIgnoreCase);
        }
    }

    public string? GetOverride(string? entityKey)
    {
        if (string.IsNullOrWhiteSpace(entityKey)) return null;
        lock (_lock)
        {
            return _overrides.TryGetValue(entityKey.Trim(), out var hex) ? hex : null;
        }
    }

    public Task SetOverrideAsync(string entityKey, string hexColor)
    {
        if (string.IsNullOrWhiteSpace(entityKey) || !TryNormalizeHex(hexColor, out var normalized))
            return Task.CompletedTask;

        var key = entityKey.Trim();
        lock (_lock)
        {
            _overrides[key] = normalized;
            SaveToDiskUnsafe();
        }

        ColorChanged?.Invoke(key, normalized);
        return Task.CompletedTask;
    }

    public Task ClearOverrideAsync(string entityKey)
    {
        if (string.IsNullOrWhiteSpace(entityKey))
            return Task.CompletedTask;

        var key = entityKey.Trim();
        bool removed;
        lock (_lock)
        {
            removed = _overrides.Remove(key);
            if (removed)
                SaveToDiskUnsafe();
        }

        if (removed)
            ColorChanged?.Invoke(key, null);

        return Task.CompletedTask;
    }

    private void LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_filePath)) return;

            var json = File.ReadAllText(_filePath);
            var loaded = JsonSerializer.Deserialize(json, ClientJsonContext.Default.DictionaryStringString);
            if (loaded == null) return;

            lock (_lock)
            {
                _overrides.Clear();
                foreach (var kvp in loaded)
                {
                    if (!string.IsNullOrWhiteSpace(kvp.Key) && TryNormalizeHex(kvp.Value, out var normalized))
                        _overrides[kvp.Key.Trim()] = normalized;
                }
            }
        }
        catch
        {
            // 文件损坏时退回空集合，不阻塞启动
        }
    }

    private void SaveToDiskUnsafe()
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var copy = new Dictionary<string, string>(_overrides, StringComparer.OrdinalIgnoreCase);
            var json = JsonSerializer.Serialize(copy, ClientJsonContext.Default.DictionaryStringString);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // 忽略磁盘写入异常
        }
    }

    internal static bool TryNormalizeHex(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input)) return false;
        if (!Color.TryParse(input.Trim(), out var c)) return false;
        normalized = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        return true;
    }
}
