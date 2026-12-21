using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Logging;
using ShiJian.Client.Servicers.Interfaces;

namespace ShiJian.Client.Servicers.Instances;

public class ShellLauncher : IShellLauncher
{
    private const string ShellExeName = "shijian-shell.exe";
    private static readonly TimeSpan DefaultReadyTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMilliseconds(200);

    private readonly Func<CancellationToken, Task<bool>> _healthCheckAsync;
    private readonly Func<bool> _isAutoLaunchEnabled;
    private readonly Func<string?> _resolveShellPath;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, bool> _startShellProcess;
    private readonly TimeSpan _readyTimeout;
    private readonly TimeSpan _pollInterval;

    public ShellLauncher(IShiJianApiClient apiClient)
        : this(
            healthCheckAsync: _ => apiClient.HealthCheckAsync(),
            isAutoLaunchEnabled: IsAutoLaunchEnabledByDefault,
            resolveShellPath: ResolveDefaultShellPath,
            fileExists: File.Exists,
            startShellProcess: StartShellProcessSilent,
            readyTimeout: DefaultReadyTimeout,
            pollInterval: DefaultPollInterval)
    {
    }

    internal ShellLauncher(
        Func<CancellationToken, Task<bool>> healthCheckAsync,
        Func<bool> isAutoLaunchEnabled,
        Func<string?> resolveShellPath,
        Func<string, bool> fileExists,
        Func<string, bool> startShellProcess,
        TimeSpan? readyTimeout = null,
        TimeSpan? pollInterval = null)
    {
        _healthCheckAsync = healthCheckAsync;
        _isAutoLaunchEnabled = isAutoLaunchEnabled;
        _resolveShellPath = resolveShellPath;
        _fileExists = fileExists;
        _startShellProcess = startShellProcess;
        _readyTimeout = readyTimeout ?? DefaultReadyTimeout;
        _pollInterval = pollInterval ?? DefaultPollInterval;
    }

    public async Task<bool> EnsureBackendReadyAsync(CancellationToken cancellationToken = default)
    {
        if (!_isAutoLaunchEnabled())
        {
            return true;
        }

        if (await SafeHealthCheckAsync(cancellationToken))
        {
            return true;
        }

        var shellPath = _resolveShellPath();
        if (string.IsNullOrWhiteSpace(shellPath) || !_fileExists(shellPath))
        {
            Logger.Warn($"[ShellLauncher] 未找到后台总管进程: {shellPath ?? "(null)"}");
            return false;
        }

        try
        {
            if (!_startShellProcess(shellPath))
            {
                Logger.Error($"[ShellLauncher] 启动后台总管失败: {shellPath}");
                return false;
            }
            Logger.Info($"[ShellLauncher] 已静默拉起后台总管: {shellPath}");
        }
        catch (Exception ex)
        {
            Logger.Error($"[ShellLauncher] 启动后台总管异常: {ex.Message}", ex);
            return false;
        }

        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < _readyTimeout)
        {
            var remaining = _readyTimeout - sw.Elapsed;
            var delay = remaining < _pollInterval ? remaining : _pollInterval;
            if (delay > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }

            if (await SafeHealthCheckAsync(cancellationToken))
            {
                Logger.Info($"[ShellLauncher] 后台服务已就绪，耗时 {sw.ElapsedMilliseconds}ms");
                return true;
            }
        }

        Logger.Warn($"[ShellLauncher] 等待后台服务就绪超时（{_readyTimeout.TotalSeconds:0.#}s）");
        return false;
    }

    private async Task<bool> SafeHealthCheckAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        try
        {
            return await _healthCheckAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsAutoLaunchEnabledByDefault()
    {
#if DEBUG
        return false;
#else
        return OperatingSystem.IsWindows() && ServerEndpoints.IsDefaultLocalServer;
#endif
    }

    private static string? ResolveDefaultShellPath()
    {
        var baseDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        return string.IsNullOrWhiteSpace(baseDir) ? null : Path.Combine(baseDir, ShellExeName);
    }

    private static bool StartShellProcessSilent(string path)
    {
        var psi = new ProcessStartInfo
        {
            FileName = path,
            WorkingDirectory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var proc = Process.Start(psi);
        return proc != null;
    }
}
