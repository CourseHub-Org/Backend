using System.Security.Cryptography;
using System.Text;
using CourseHub.BLL.Options;
using Microsoft.Extensions.Options;

namespace CourseHub.BLL.Services;

public sealed class RefreshTokenProtector
{
    private static readonly byte[] AssociatedData = Encoding.UTF8.GetBytes("CourseHub.RefreshToken.v1");
    private readonly byte[] _key;

    public RefreshTokenProtector(IOptions<JwtOptions> options)
    {
        _key = SHA256.HashData(Encoding.UTF8.GetBytes($"CourseHub.RefreshToken:{options.Value.Key}"));
    }

    public string Protect(string token)
    {
        var plaintext = Encoding.UTF8.GetBytes(token);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(_key, tag.Length))
            aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData);

        var payload = new byte[nonce.Length + tag.Length + ciphertext.Length];
        nonce.CopyTo(payload, 0);
        tag.CopyTo(payload, nonce.Length);
        ciphertext.CopyTo(payload, nonce.Length + tag.Length);
        return Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public bool TryUnprotect(string protectedToken, out string token)
    {
        token = string.Empty;
        try
        {
            var base64 = protectedToken.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight((base64.Length + 3) / 4 * 4, '=');
            var payload = Convert.FromBase64String(base64);
            if (payload.Length <= 28) return false;

            var nonce = payload.AsSpan(0, 12);
            var tag = payload.AsSpan(12, 16);
            var ciphertext = payload.AsSpan(28);
            var plaintext = new byte[ciphertext.Length];
            using (var aes = new AesGcm(_key, tag.Length))
                aes.Decrypt(nonce, ciphertext, tag, plaintext, AssociatedData);
            token = Encoding.UTF8.GetString(plaintext);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
