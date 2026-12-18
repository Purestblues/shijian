using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ShiJian.Client.Servicers.Interfaces;

/// <summary>
/// 应用与网站手动自定义代表色的本地持久化存储。
/// Key 约定为稳定实体键（如 "app:12"、"site:5"）。
/// </summary>
public interface IEntityColorStore
{
    IReadOnlyDictionary<string, string> GetOverridesSnapshot();

    string? GetOverride(string? entityKey);

    Task SetOverrideAsync(string entityKey, string hexColor);

    Task ClearOverrideAsync(string entityKey);

    event Action<string, string?>? ColorChanged;
}
