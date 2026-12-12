namespace ShiJian.Client.Servicers.Interfaces;

/// <summary>
/// 系统凭据库读写抽象（Windows Credential Manager / macOS Keychain），避免明文密钥落盘。
/// </summary>
public interface ICredentialStore
{
    string? ReadSecret(string targetName);
    void WriteSecret(string targetName, string secret);
    void DeleteSecret(string targetName);
    bool HasSecret(string targetName);
}
