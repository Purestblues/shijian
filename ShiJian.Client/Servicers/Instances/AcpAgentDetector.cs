using System;
using System.Collections.Generic;
using System.IO;
using ShiJian.Client.Servicers.Interfaces;

namespace ShiJian.Client.Servicers.Instances;

public sealed class AcpAgentDetector : IAcpAgentDetector
{
    private sealed record KnownAcpSpec(
        string Id,
        string DisplayName,
        string ExecutableName,
        string Args);

    private static readonly KnownAcpSpec[] KnownAgents =
    [
        new("acp-opencode", "OpenCode (ACP)", "opencode", "acp"),
        new("acp-gemini", "Gemini CLI (ACP)", "gemini", "--experimental-acp"),
        new("acp-claude-code", "Claude Code (ACP)", "claude-code-acp", string.Empty),
        new("acp-codex", "Codex CLI (ACP)", "codex-acp", string.Empty),
        new("acp-goose", "Goose (ACP)", "goose", "acp"),
        new("acp-qwen", "Qwen Code (ACP)", "qwen", "--acp"),
        new("acp-kimi", "Kimi CLI (ACP)", "kimi", "acp"),
        new("acp-auggie", "Auggie (ACP)", "auggie", "--acp")
    ];

    public IReadOnlyList<DetectedAcpAgent> DetectInstalledAgents()
    {
        var dirs = CollectSearchDirectories(OperatingSystem.IsWindows());
        return DetectInDirectories(dirs, OperatingSystem.IsWindows());
    }

    internal static IReadOnlyList<DetectedAcpAgent> DetectInDirectories(
        IEnumerable<string> searchDirectories,
        bool isWindows)
    {
        var results = new List<DetectedAcpAgent>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var validDirs = new List<string>();
        var seenDirs = new HashSet<string>(
            isWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var rawDir in searchDirectories)
        {
            if (string.IsNullOrWhiteSpace(rawDir)) continue;
            var dir = rawDir.Trim().Trim('"');
            if (!seenDirs.Add(dir)) continue;
            if (Directory.Exists(dir)) validDirs.Add(dir);
        }

        string[] extensions = isWindows ? [".exe", ".cmd", ".bat", ".com", ""] : [""];

        foreach (var spec in KnownAgents)
        {
            if (seenIds.Contains(spec.Id)) continue;

            var matchedPath = FindExecutable(spec.ExecutableName, validDirs, extensions);
            if (matchedPath == null) continue;

            seenIds.Add(spec.Id);
            results.Add(new DetectedAcpAgent(
                spec.Id,
                spec.DisplayName,
                matchedPath,
                spec.Args,
                matchedPath));
        }

        return results;
    }

    internal static string? ResolveCommandPath(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var trimmed = command.Trim().Trim('"');
        if (File.Exists(trimmed)) return trimmed;

        if (Path.IsPathRooted(trimmed)) return null;

        var dirs = CollectSearchDirectories(OperatingSystem.IsWindows());
        string[] extensions = OperatingSystem.IsWindows() ? [".exe", ".cmd", ".bat", ".com", ""] : [""];
        return FindExecutable(trimmed, dirs, extensions);
    }

    private static string? FindExecutable(
        string executableName,
        IReadOnlyList<string> validDirs,
        string[] extensions)
    {
        foreach (var dir in validDirs)
        {
            foreach (var ext in extensions)
            {
                var fileName = !string.IsNullOrEmpty(ext) &&
                               executableName.EndsWith(ext, StringComparison.OrdinalIgnoreCase)
                    ? executableName
                    : executableName + ext;
                var candidate = Path.Combine(dir, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static List<string> CollectSearchDirectories(bool isWindows)
    {
        var dirs = new List<string>();
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            var sep = isWindows ? ';' : ':';
            dirs.AddRange(pathEnv.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (isWindows)
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(appData))
            {
                dirs.Add(Path.Combine(appData, "npm"));
            }
            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                dirs.Add(Path.Combine(localAppData, "Programs"));
                dirs.Add(Path.Combine(localAppData, "Microsoft", "WinGet", "Links"));
            }
            if (!string.IsNullOrWhiteSpace(home))
            {
                dirs.Add(Path.Combine(home, ".local", "bin"));
                dirs.Add(Path.Combine(home, ".cargo", "bin"));
                dirs.Add(Path.Combine(home, ".bun", "bin"));
            }
        }
        else
        {
            dirs.Add("/opt/homebrew/bin");
            dirs.Add("/usr/local/bin");
            if (!string.IsNullOrWhiteSpace(home))
            {
                dirs.Add(Path.Combine(home, ".local", "bin"));
                dirs.Add(Path.Combine(home, ".cargo", "bin"));
                dirs.Add(Path.Combine(home, ".npm-global", "bin"));
                dirs.Add(Path.Combine(home, ".bun", "bin"));
            }
        }

        return dirs;
    }
}
