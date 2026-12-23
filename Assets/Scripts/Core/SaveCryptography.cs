using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Obfuscation-grade encryption for save files: AES-256-CBC with a key embedded
/// in the build. Protects against casual tampering and content spoilers — not
/// against a determined reverser (the key ships inside the client binary).
///
/// Container format:
///   bytes 0-3   — magic "ESOF"
///   bytes 4-19  — random IV per file (16 bytes, AES block size)
///   bytes 20-51 — HMAC-SHA256 over (IV + ciphertext)
///   bytes 52..  — AES-256-CBC-PKCS7 ciphertext
///
/// A save that fails the HMAC check (edited or corrupted) is rejected as a
/// whole — the caller falls back to the next backup, so a tampered main file
/// cannot silently feed the game false state.
/// </summary>
public static class SaveCryptography
{
    private const uint Magic = 0x464F5345; // "ESOF" little-endian

    // Key material. Change these to invalidate every existing save.
    private static readonly byte[] Key = Convert.FromBase64String(
        "xJ8mQ2vR7wL5tY9pE3uK6hN1cB4zA0sD8fG+jM2oI5k="); // 32 bytes, AES-256
    private static readonly byte[] MacKey = Convert.FromBase64String(
        "hT3wZ9nQ6yB2vX8cL5rJ7mK4pE1uS0aF+gD3iO6tN2w="); // 32 bytes, HMAC-SHA256

    private const int IvLength = 16;   // AES block size — CBC requires a full block
    private const int HmacLength = 32; // SHA-256 digest size
    private const int HeaderLength = 4 + IvLength; // magic + IV

    /// <summary>
    /// Serializes <paramref name="json"/> into the encrypted container and writes
    /// it to <paramref name="path"/>, overwriting any existing file.
    /// Safe to call from a background thread (no Unity API).
    /// </summary>
    public static void WriteEncrypted(string path, string json)
    {
        byte[] plaintext = Encoding.UTF8.GetBytes(json);

        // Fresh IV per write — the same plaintext never produces the same file.
        byte[] iv = new byte[IvLength];
        RandomNumberGenerator.Fill(iv);

        byte[] ciphertext;
        using (var aes = Aes.Create())
        {
            aes.Key = Key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            using (var encryptor = aes.CreateEncryptor())
                ciphertext = encryptor.TransformFinalBlock(plaintext, 0, plaintext.Length);
        }

        // HMAC authenticates IV + ciphertext so the container cannot be bit-flipped.
        byte[] mac;
        using (var hmac = new HMACSHA256(MacKey))
            mac = hmac.ComputeHash(Combine(iv, ciphertext));

        // Single WriteAllBytes — no partially written file.
        byte[] fileBytes = new byte[HeaderLength + HmacLength + ciphertext.Length];
        Buffer.BlockCopy(BitConverter.GetBytes(Magic), 0, fileBytes, 0, 4);
        Buffer.BlockCopy(iv, 0, fileBytes, 4, IvLength);
        Buffer.BlockCopy(mac, 0, fileBytes, HeaderLength, HmacLength);
        Buffer.BlockCopy(ciphertext, 0, fileBytes, HeaderLength + HmacLength, ciphertext.Length);

        File.WriteAllBytes(path, fileBytes);
    }

    /// <summary>
    /// Reads and decrypts a save file. Returns false (with null) when the file
    /// is missing, was not written by this format, or fails the integrity check
    /// — the caller treats it like a corrupt slot and falls back to a backup.
    /// Safe to call from a background thread (no Unity API).
    /// </summary>
    public static bool TryReadEncrypted(string path, out string json)
    {
        json = null;
        if (!File.Exists(path)) return false;

        byte[] fileBytes;
        try { fileBytes = File.ReadAllBytes(path); }
        catch (Exception) { return false; }

        // Minimum plausible size: header + HMAC + at least one AES block.
        if (fileBytes.Length < HeaderLength + HmacLength + 16) return false;

        // Magic check doubles as a format detector — a plain-JSON file can never
        // start with these bytes, so stale unencrypted saves are simply "missing".
        if (BitConverter.ToUInt32(fileBytes, 0) != Magic) return false;

        byte[] iv = new byte[IvLength];
        Buffer.BlockCopy(fileBytes, 4, iv, 0, IvLength);

        int cipherOffset = HeaderLength + HmacLength;
        int cipherLength = fileBytes.Length - cipherOffset;

        // Verify HMAC before decrypting — never trust the ciphertext first.
        byte[] expectedMac = new byte[HmacLength];
        Buffer.BlockCopy(fileBytes, HeaderLength, expectedMac, 0, HmacLength);

        byte[] actualMac;
        using (var hmac = new HMACSHA256(MacKey))
            actualMac = hmac.ComputeHash(Combine(iv, SubArray(fileBytes, cipherOffset, cipherLength)));
        if (!FixedTimeEquals(expectedMac, actualMac)) return false;

        try
        {
            using (var aes = Aes.Create())
            {
                aes.Key = Key;
                aes.IV = iv;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                using (var decryptor = aes.CreateDecryptor())
                {
                    byte[] plaintext = decryptor.TransformFinalBlock(fileBytes, cipherOffset, cipherLength);
                    json = Encoding.UTF8.GetString(plaintext);
                    return json.Length > 0;
                }
            }
        }
        catch (CryptographicException) { return false; }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static byte[] Combine(byte[] first, byte[] second)
    {
        byte[] result = new byte[first.Length + second.Length];
        Buffer.BlockCopy(first, 0, result, 0, first.Length);
        Buffer.BlockCopy(second, 0, result, first.Length, second.Length);
        return result;
    }

    private static byte[] SubArray(byte[] source, int offset, int length)
    {
        byte[] result = new byte[length];
        Buffer.BlockCopy(source, offset, result, 0, length);
        return result;
    }

    /// <summary>Constant-time comparison — no early exit on first differing byte.</summary>
    private static bool FixedTimeEquals(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }
}
