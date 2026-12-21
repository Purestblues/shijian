namespace ShiJian.Client.Models;

/// <summary>
/// 设置页「AI 与 MCP」中的常用操作示例提示词条目。
/// </summary>
public class McpExamplePromptItem
{
    public string Key { get; init; } = string.Empty;

    public string Tag { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string Prompt { get; init; } = string.Empty;

    public string CopyAutomationName { get; init; } = string.Empty;
}
