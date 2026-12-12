using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ShiJian.Client.Logging;
using ShiJian.Client.Servicers.Interfaces;

namespace ShiJian.Client.Servicers.Instances;

public sealed class OsCredentialStore : ICredentialStore
{
    public const string AiReviewApiKeyTarget = "ShiJian.AiReview.ApiKey";

    public static string GetEngineApiKeyTarget(string engineId)
    {
        var normalized = string.IsNullOrWhiteSpace(engineId) ? "default" : engineId.Trim();
        return $"ShiJian.AiReview.Engine.{normalized}.ApiKey";
    }

    public static string? ReadEngineSecret(ICredentialStore store, string? engineId)
    {
        if (string.IsNullOrWhiteSpace(engineId))
        {
            return store.ReadSecret(AiReviewApiKeyTarget);
        }

        var secret = store.ReadSecret(GetEngineApiKeyTarget(engineId));
        if (!string.IsNullOrEmpty(secret))
        {
            return secret;
        }

        // 兼容 v10 单引擎迁移过来的 legacy-openai 凭据
        if (string.Equals(engineId.Trim(), "legacy-openai", StringComparison.OrdinalIgnoreCase))
        {
            return store.ReadSecret(AiReviewApiKeyTarget);
        }

        return null;
    }

    public string? ReadSecret(string targetName)
    {
        if (string.IsNullOrWhiteSpace(targetName)) return null;

        if (OperatingSystem.IsWindows())
            return WindowsCredRead(targetName);
        if (OperatingSystem.IsMacOS())
            return MacKeychainRead(targetName);
        return null;
    }

    public void WriteSecret(string targetName, string secret)
    {
        if (string.IsNullOrWhiteSpace(targetName))
            throw new ArgumentException("Credential target name cannot be empty.", nameof(targetName));

        if (OperatingSystem.IsWindows())
            WindowsCredWrite(targetName, secret);
        else if (OperatingSystem.IsMacOS())
            MacKeychainWrite(targetName, secret);
        else
            throw new PlatformNotSupportedException("OS credential store is not supported on this platform.");
    }

    public void DeleteSecret(string targetName)
    {
        if (string.IsNullOrWhiteSpace(targetName)) return;

        if (OperatingSystem.IsWindows())
            WindowsCredDelete(targetName);
        else if (OperatingSystem.IsMacOS())
            MacKeychainDelete(targetName);
    }

    public bool HasSecret(string targetName) => !string.IsNullOrEmpty(ReadSecret(targetName));

    private static string? WindowsCredRead(string targetName)
    {
        if (!CredReadW(targetName, CredTypeGeneric, 0, out var credPtr) || credPtr == IntPtr.Zero)
            return null;

        try
        {
            var cred = Marshal.PtrToStructure<NativeCredential>(credPtr);
            if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize <= 0)
                return string.Empty;

            var bytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CredFree(credPtr);
        }
    }

    private static void WindowsCredWrite(string targetName, string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        var blobPtr = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blobPtr, bytes.Length);
            var cred = new NativeCredential
            {
                Flags = 0,
                Type = CredTypeGeneric,
                TargetName = targetName,
                Comment = "ShiJian AI Review Secret",
                LastWritten = 0,
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blobPtr,
                Persist = CredPersistLocalMachine,
                AttributeCount = 0,
                Attributes = IntPtr.Zero,
                TargetAlias = null,
                UserName = Environment.UserName
            };

            if (!CredWriteW(ref cred, 0))
            {
                var err = Marshal.GetLastWin32Error();
                throw new InvalidOperationException($"保存系统凭据失败 (Win32 {err})");
            }
        }
        finally
        {
            Marshal.ZeroFreeGlobalAllocUnicode(IntPtr.Zero);
            Marshal.FreeHGlobal(blobPtr);
        }
    }

    private static void WindowsCredDelete(string targetName)
    {
        if (!CredDeleteW(targetName, CredTypeGeneric, 0))
        {
            var err = Marshal.GetLastWin32Error();
            if (err != 1168) // ERROR_NOT_FOUND
                Logger.Warn($"删除系统凭据返回状态 {err}");
        }
    }

    private static string? MacKeychainRead(string targetName)
    {
        try
        {
            var psi = new ProcessStartInfo("/usr/bin/security")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("find-generic-password");
            psi.ArgumentList.Add("-a");
            psi.ArgumentList.Add(Environment.UserName);
            psi.ArgumentList.Add("-s");
            psi.ArgumentList.Add(targetName);
            psi.ArgumentList.Add("-w");

            using var proc = Process.Start(psi);
            if (proc == null) return null;
            var output = proc.StandardOutput.ReadToEnd().TrimEnd('\r', '\n');
            proc.WaitForExit(3000);
            return proc.ExitCode == 0 ? output : null;
        }
        catch
        {
            return null;
        }
    }

    private static void MacKeychainWrite(string targetName, string secret)
    {
        var psi = new ProcessStartInfo("/usr/bin/security")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("add-generic-password");
        psi.ArgumentList.Add("-U");
        psi.ArgumentList.Add("-a");
        psi.ArgumentList.Add(Environment.UserName);
        psi.ArgumentList.Add("-s");
        psi.ArgumentList.Add(targetName);
        psi.ArgumentList.Add("-w");
        psi.ArgumentList.Add(secret);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("无法启动 macOS security 工具");
        proc.WaitForExit(5000);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException("写入 macOS Keychain 失败");
    }

    private static void MacKeychainDelete(string targetName)
    {
        try
        {
            var psi = new ProcessStartInfo("/usr/bin/security")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("delete-generic-password");
            psi.ArgumentList.Add("-a");
            psi.ArgumentList.Add(Environment.UserName);
            psi.ArgumentList.Add("-s");
            psi.ArgumentList.Add(targetName);

            using var proc = Process.Start(psi);
            proc?.WaitForExit(3000);
        }
        catch
        {
        }
    }

    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public string? TargetName;
        public string? Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref NativeCredential userCredential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredFree", SetLastError = true)]
    private static extern void CredFree(IntPtr buffer);
}
