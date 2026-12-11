using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MySqlConnector;

namespace BattleArenaServer;

public sealed record Account(int Id, string Login, string Nickname);

public sealed class PlayerRepository(Db db)
{
    static readonly Regex LoginFormat = new(@"\A[A-Za-z0-9_]{3,24}\z", RegexOptions.CultureInvariant);
    static readonly Regex NickFormat = new(@"\A[\p{L}\p{Nd}_-]{2,12}\z", RegexOptions.CultureInvariant);
    public static bool ValidNick(string nick) => NickFormat.IsMatch(nick);
    static byte[] Derive(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(password, salt, 160000, HashAlgorithmName.SHA256, 32);

    public async Task<string> RegisterAsync(string login, string password)
    {
        if (!LoginFormat.IsMatch(login) || password.Length is < 8 or > 96) return "InvalidCredentialsFormat";
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        await using var con = await db.OpenAsync();
        await using var cmd = new MySqlCommand("INSERT INTO players(login_id,password_salt,password_hash) VALUES(@login,@salt,@hash)", con);
        cmd.Parameters.AddWithValue("@login", login);
        cmd.Parameters.AddWithValue("@salt", salt);
        cmd.Parameters.AddWithValue("@hash", Derive(password, salt));
        try { await cmd.ExecuteNonQueryAsync(); return "OK"; }
        catch (MySqlException e) when (e.Number == 1062) { return "IdTaken"; }
    }

    public async Task<Account?> LoginAsync(string login, string password)
    {
        if (!LoginFormat.IsMatch(login) || password.Length is < 8 or > 96) return null;
        await using var con = await db.OpenAsync();
        await using var cmd = new MySqlCommand("SELECT id,login_id,nickname,password_salt,password_hash FROM players WHERE login_id=@login",con);
        cmd.Parameters.AddWithValue("@login", login);
        await using var row = await cmd.ExecuteReaderAsync();
        if (!await row.ReadAsync()) return null;
        byte[] hash = Derive(password,(byte[])row["password_salt"]);
        if (!CryptographicOperations.FixedTimeEquals(hash,(byte[])row["password_hash"])) return null;
        return new Account(row.GetInt32(0),row.GetString(1),row.IsDBNull(2) ? "" : row.GetString(2));
    }

    public async Task<bool> CanUseNicknameAsync(int id, string nick)
    {
        if (!ValidNick(nick)) return false;
        await using var con = await db.OpenAsync();
        await using var cmd = new MySqlCommand("SELECT COUNT(*) FROM players WHERE nickname=@n AND id<>@id",con);
        cmd.Parameters.AddWithValue("@n",nick);
        cmd.Parameters.AddWithValue("@id",id);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 0;
    }

    public async Task<bool> ConfirmNicknameAsync(int id, string nick)
    {
        if (!ValidNick(nick)) return false;
        await using var con = await db.OpenAsync();
        await using var cmd = new MySqlCommand("UPDATE players SET nickname=@n WHERE id=@id",con);
        cmd.Parameters.AddWithValue("@n",nick);
        cmd.Parameters.AddWithValue("@id",id);
        try { return await cmd.ExecuteNonQueryAsync() == 1; }
        catch (MySqlException e) when (e.Number == 1062) { return false; }
    }
}
