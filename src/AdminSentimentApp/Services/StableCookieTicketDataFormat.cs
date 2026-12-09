using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;

namespace AdminSentimentApp.Services;

/// <summary>
/// Encrypts auth cookies using a deterministic AES-256-GCM key derived from app configuration
/// so persistent admin login cookies remain valid across Render container restarts.
/// </summary>
public sealed class StableCookieTicketDataFormat : ISecureDataFormat<AuthenticationTicket>
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public StableCookieTicketDataFormat(string secret, string purpose)
    {
        _key = SHA256.HashData(Encoding.UTF8.GetBytes($"VibeSense::{purpose}::{secret}"));
    }

    public string Protect(AuthenticationTicket data) => Protect(data, null);

    public string Protect(AuthenticationTicket data, string? purpose)
    {
        var plaintext = TicketSerializer.Default.Serialize(data);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        var combined = new byte[NonceSize + TagSize + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, combined, NonceSize, TagSize);
        Buffer.BlockCopy(ciphertext, 0, combined, NonceSize + TagSize, ciphertext.Length);
        return WebEncoders.Base64UrlEncode(combined);
    }

    public AuthenticationTicket? Unprotect(string? protectedText) => Unprotect(protectedText, null);

    public AuthenticationTicket? Unprotect(string? protectedText, string? purpose)
    {
        if (string.IsNullOrWhiteSpace(protectedText)) return null;
        try
        {
            var combined = WebEncoders.Base64UrlDecode(protectedText);
            if (combined.Length < NonceSize + TagSize) return null;

            var nonce = combined.AsSpan(0, NonceSize);
            var tag = combined.AsSpan(NonceSize, TagSize);
            var ciphertext = combined.AsSpan(NonceSize + TagSize);
            var plaintext = new byte[ciphertext.Length];

            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            return TicketSerializer.Default.Deserialize(plaintext);
        }
        catch
        {
            return null;
        }
    }
}
