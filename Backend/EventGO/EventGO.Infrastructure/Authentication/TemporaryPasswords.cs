using System.Security.Cryptography;

namespace EventGO.Infrastructure.Authentication;

/// <summary>Mật khẩu tạm cho tài khoản do Admin cấp (UC22 luồng 4D).</summary>
public static class TemporaryPasswords
{
    public const int Length = 12;

    // Bỏ các ký tự dễ nhầm khi đọc cho người dùng (I/l/1, O/0).
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%^&*?-_";
    private const string All = Upper + Lower + Digits + Symbols;

    /// <summary>
    /// 12 ký tự sinh bằng RandomNumberGenerator, luôn có chữ hoa, chữ thường,
    /// chữ số và ký tự đặc biệt để thỏa quy tắc mật khẩu của Identity.
    /// </summary>
    public static string Generate()
    {
        var characters = new char[Length];
        characters[0] = Pick(Upper);
        characters[1] = Pick(Lower);
        characters[2] = Pick(Digits);
        characters[3] = Pick(Symbols);
        for (var i = 4; i < Length; i++)
        {
            characters[i] = Pick(All);
        }

        RandomNumberGenerator.Shuffle(characters.AsSpan());
        return new string(characters);
    }

    private static char Pick(string alphabet) =>
        alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
}
