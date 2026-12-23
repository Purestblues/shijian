use aes_gcm::{
    aead::{Aead, KeyInit, Payload},
    Aes256Gcm, Nonce,
};
use argon2::{Algorithm, Argon2, Params, Version};
use base64::{engine::general_purpose::STANDARD as BASE64, Engine as _};
use serde::{Deserialize, Serialize};

use crate::error::AppError;

pub const BACKUP_CIPHER: &str = "AES-256-GCM";
pub const BACKUP_KDF: &str = "Argon2id";
pub const MIN_BACKUP_PASSWORD_LEN: usize = 8;

pub const DEFAULT_MEMORY_KIB: u32 = 65_536; // 64 MiB
pub const DEFAULT_ITERATIONS: u32 = 3;
pub const DEFAULT_PARALLELISM: u32 = 1;

const SALT_LEN: usize = 16;
const NONCE_LEN: usize = 12;
const KEY_LEN: usize = 32;

const MIN_MEMORY_KIB: u32 = 8_192;
const MAX_MEMORY_KIB: u32 = 524_288;
const MIN_ITERATIONS: u32 = 1;
const MAX_ITERATIONS: u32 = 20;
const MIN_PARALLELISM: u32 = 1;
const MAX_PARALLELISM: u32 = 16;

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct BackupEncryptionInfo {
    pub cipher: String,
    pub kdf: String,
    pub salt_base64: String,
    pub nonce_base64: String,
    pub memory_kib: u32,
    pub iterations: u32,
    pub parallelism: u32,
}

/// 校验导出密码规则：非空且至少 8 个 Unicode 字符。
pub fn validate_password(password: &str) -> Result<(), AppError> {
    if password.chars().count() < MIN_BACKUP_PASSWORD_LEN {
        return Err(AppError::Business(format!(
            "导出密码长度不能少于 {} 位",
            MIN_BACKUP_PASSWORD_LEN
        )));
    }
    Ok(())
}

/// 构造外层 manifest 绑定的规范 AAD，防止攻击者篡改算法参数或降级头字段。
pub fn build_aad(
    format_version: u32,
    app_name: &str,
    includes_cloud_backup_data: bool,
    info: &BackupEncryptionInfo,
) -> Vec<u8> {
    format!(
        "v={}|app={}|cloud={}|cipher={}|kdf={}|salt={}|nonce={}|m={}|t={}|p={}",
        format_version,
        app_name,
        if includes_cloud_backup_data { 1 } else { 0 },
        info.cipher,
        info.kdf,
        info.salt_base64,
        info.nonce_base64,
        info.memory_kib,
        info.iterations,
        info.parallelism
    )
    .into_bytes()
}

/// 使用 Argon2id + AES-256-GCM 对备份载荷进行认证加密。
pub fn encrypt_payload(
    plaintext: &[u8],
    password: &str,
    format_version: u32,
    app_name: &str,
    includes_cloud_backup_data: bool,
) -> Result<(Vec<u8>, BackupEncryptionInfo), AppError> {
    validate_password(password)?;

    let mut salt = [0u8; SALT_LEN];
    let mut nonce_bytes = [0u8; NONCE_LEN];
    fill_os_random(&mut salt)?;
    fill_os_random(&mut nonce_bytes)?;

    let info = BackupEncryptionInfo {
        cipher: BACKUP_CIPHER.to_string(),
        kdf: BACKUP_KDF.to_string(),
        salt_base64: BASE64.encode(salt),
        nonce_base64: BASE64.encode(nonce_bytes),
        memory_kib: DEFAULT_MEMORY_KIB,
        iterations: DEFAULT_ITERATIONS,
        parallelism: DEFAULT_PARALLELISM,
    };

    let mut key = derive_key(password, &salt, info.memory_kib, info.iterations, info.parallelism)?;
    let aad = build_aad(format_version, app_name, includes_cloud_backup_data, &info);

    let encrypt_res = (|| {
        let cipher = Aes256Gcm::new_from_slice(&key)
            .map_err(|_| AppError::Internal("初始化 AES-256-GCM 失败".to_string()))?;
        let nonce = Nonce::from_slice(&nonce_bytes);
        cipher
            .encrypt(
                nonce,
                Payload {
                    msg: plaintext,
                    aad: &aad,
                },
            )
            .map_err(|_| AppError::Internal("加密备份数据失败".to_string()))
    })();

    key.fill(0);
    let ciphertext = encrypt_res?;
    Ok((ciphertext, info))
}

/// 使用 Argon2id + AES-256-GCM 解密并校验备份载荷。
pub fn decrypt_payload(
    ciphertext: &[u8],
    password: &str,
    format_version: u32,
    app_name: &str,
    includes_cloud_backup_data: bool,
    info: &BackupEncryptionInfo,
) -> Result<Vec<u8>, AppError> {
    if password.is_empty() {
        return Err(AppError::Business("密码错误或数据包已损坏".to_string()));
    }
    if info.cipher != BACKUP_CIPHER || info.kdf != BACKUP_KDF {
        return Err(AppError::Business(format!(
            "不支持的备份加密算法: {} / {}",
            info.cipher, info.kdf
        )));
    }
    if !(MIN_MEMORY_KIB..=MAX_MEMORY_KIB).contains(&info.memory_kib)
        || !(MIN_ITERATIONS..=MAX_ITERATIONS).contains(&info.iterations)
        || !(MIN_PARALLELISM..=MAX_PARALLELISM).contains(&info.parallelism)
    {
        return Err(AppError::Business("备份加密参数超出安全范围".to_string()));
    }

    let salt = BASE64
        .decode(info.salt_base64.trim())
        .map_err(|_| AppError::Business("密码错误或数据包已损坏".to_string()))?;
    let nonce_bytes = BASE64
        .decode(info.nonce_base64.trim())
        .map_err(|_| AppError::Business("密码错误或数据包已损坏".to_string()))?;
    if salt.len() < 8 || nonce_bytes.len() != NONCE_LEN {
        return Err(AppError::Business("密码错误或数据包已损坏".to_string()));
    }

    let mut key = derive_key(password, &salt, info.memory_kib, info.iterations, info.parallelism)?;
    let aad = build_aad(format_version, app_name, includes_cloud_backup_data, info);

    let decrypt_res = (|| {
        let cipher = Aes256Gcm::new_from_slice(&key)
            .map_err(|_| AppError::Business("密码错误或数据包已损坏".to_string()))?;
        let nonce = Nonce::from_slice(&nonce_bytes);
        cipher
            .decrypt(
                nonce,
                Payload {
                    msg: ciphertext,
                    aad: &aad,
                },
            )
            .map_err(|_| AppError::Business("密码错误或数据包已损坏".to_string()))
    })();

    key.fill(0);
    decrypt_res
}

fn derive_key(
    password: &str,
    salt: &[u8],
    memory_kib: u32,
    iterations: u32,
    parallelism: u32,
) -> Result<[u8; KEY_LEN], AppError> {
    let params = Params::new(memory_kib, iterations, parallelism, Some(KEY_LEN))
        .map_err(|_| AppError::Business("备份加密参数无效".to_string()))?;
    let argon2 = Argon2::new(Algorithm::Argon2id, Version::V0x13, params);
    let mut key = [0u8; KEY_LEN];
    argon2
        .hash_password_into(password.as_bytes(), salt, &mut key)
        .map_err(|_| AppError::Business("密码派生密钥失败".to_string()))?;
    Ok(key)
}

#[cfg(windows)]
fn fill_os_random(buf: &mut [u8]) -> Result<(), AppError> {
    #[link(name = "bcrypt")]
    extern "system" {
        fn BCryptGenRandom(
            hAlgorithm: *mut core::ffi::c_void,
            pbBuffer: *mut u8,
            cbBuffer: u32,
            dwFlags: u32,
        ) -> i32;
    }
    const BCRYPT_USE_SYSTEM_PREFERRED_RNG: u32 = 0x0000_0002;
    let status = unsafe {
        BCryptGenRandom(
            core::ptr::null_mut(),
            buf.as_mut_ptr(),
            buf.len() as u32,
            BCRYPT_USE_SYSTEM_PREFERRED_RNG,
        )
    };
    if status == 0 {
        Ok(())
    } else {
        Err(AppError::Internal("无法从操作系统获取安全随机数".to_string()))
    }
}

#[cfg(unix)]
fn fill_os_random(buf: &mut [u8]) -> Result<(), AppError> {
    use std::io::Read;
    let mut f = std::fs::File::open("/dev/urandom")
        .map_err(|_| AppError::Internal("无法打开 /dev/urandom 获取安全随机数".to_string()))?;
    f.read_exact(buf)
        .map_err(|_| AppError::Internal("读取安全随机数失败".to_string()))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn round_trip_with_unicode_password() {
        let plain = b"hello shijian backup secret payload";
        let pwd = "时见-Backup#2026!";

        let (cipher, info) = encrypt_payload(plain, pwd, 2, "ShiJian", true).unwrap();
        assert_ne!(cipher.as_slice(), plain);
        assert_eq!(info.cipher, BACKUP_CIPHER);
        assert_eq!(info.kdf, BACKUP_KDF);

        let decrypted = decrypt_payload(&cipher, pwd, 2, "ShiJian", true, &info).unwrap();
        assert_eq!(decrypted, plain);
    }

    #[test]
    fn rejects_short_password_wrong_password_and_tampering() {
        assert!(validate_password("").is_err());
        assert!(validate_password("1234567").is_err());
        assert!(validate_password("12345678").is_ok());
        assert!(validate_password("一二三四五六七八").is_ok());

        let plain = b"sensitive-cloud-credentials";
        let (mut cipher, info) = encrypt_payload(plain, "correct-password-1", 2, "ShiJian", true).unwrap();

        // 错误密码
        assert!(decrypt_payload(&cipher, "wrong-password-1", 2, "ShiJian", true, &info).is_err());
        // 篡改 AAD 字段（例如 includes_cloud_backup_data）
        assert!(decrypt_payload(&cipher, "correct-password-1", 2, "ShiJian", false, &info).is_err());
        // 篡改密文
        cipher[0] ^= 0x55;
        assert!(decrypt_payload(&cipher, "correct-password-1", 2, "ShiJian", true, &info).is_err());
    }
}
