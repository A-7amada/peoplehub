using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
namespace PeopleHub.Web.Services;

/// <summary>Persists the ASP.NET Data Protection key ring in PostgreSQL so 2FA secrets and cookies survive a host restart on a
/// free tier with an ephemeral disk. Each key is stored AES-GCM encrypted with a key derived from a passphrase held in the host
/// environment (DATA_PROTECTION_SECRET), so a database copy alone does not expose the key ring. Table DataProtectionKeys has no
/// TenantId and is not tenant data. Use only with a passphrase; without one the app falls back to the file system.</summary>
public sealed class DbKeyRing : IXmlRepository
{
    readonly string _connection; readonly byte[] _key;
    public DbKeyRing(string connection, string passphrase)
    {
        _connection = connection;
        _key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), Encoding.UTF8.GetBytes("peoplehub-dp-keyring-v1"), 100_000, HashAlgorithmName.SHA256, 32);
    }
    async Task<Npgsql.NpgsqlConnection> OpenAsync()
    {
        var c = new Npgsql.NpgsqlConnection(_connection); await c.OpenAsync();
        // A non-owner application role (row-level security rollout) has no CREATE right on the schema, and CREATE TABLE IF NOT EXISTS needs it even when the table exists. So create only when the table is missing.
        await using (var chk = new Npgsql.NpgsqlCommand("SELECT to_regclass('\"DataProtectionKeys\"') IS NOT NULL", c)) { if ((bool)(await chk.ExecuteScalarAsync())!) return c; }
        await using var cmd = new Npgsql.NpgsqlCommand("CREATE TABLE IF NOT EXISTS \"DataProtectionKeys\" (\"FriendlyName\" text PRIMARY KEY, \"Payload\" text NOT NULL, \"CreatedAt\" timestamptz NOT NULL DEFAULT now())", c);
        await cmd.ExecuteNonQueryAsync(); return c;
    }
    public string Encrypt(string xml)
    {
        var nonce = RandomNumberGenerator.GetBytes(12); var plain = Encoding.UTF8.GetBytes(xml); var cipher = new byte[plain.Length]; var tag = new byte[16];
        using var gcm = new AesGcm(_key, 16); gcm.Encrypt(nonce, plain, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }
    public string Decrypt(string payload)
    {
        var all = Convert.FromBase64String(payload); var plain = new byte[all.Length - 28];
        using var gcm = new AesGcm(_key, 16); gcm.Decrypt(all[..12], all[28..], all[12..28], plain);
        return Encoding.UTF8.GetString(plain);
    }
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var c = OpenAsync().GetAwaiter().GetResult();
        using var cmd = new Npgsql.NpgsqlCommand("SELECT \"Payload\" FROM \"DataProtectionKeys\" ORDER BY \"CreatedAt\"", c);
        using var r = cmd.ExecuteReader(); var list = new List<XElement>();
        while (r.Read()) list.Add(XElement.Parse(Decrypt(r.GetString(0))));
        return list;
    }
    public void StoreElement(XElement element, string friendlyName)
    {
        using var c = OpenAsync().GetAwaiter().GetResult();
        using var cmd = new Npgsql.NpgsqlCommand("INSERT INTO \"DataProtectionKeys\"(\"FriendlyName\",\"Payload\") VALUES (@n,@p) ON CONFLICT (\"FriendlyName\") DO UPDATE SET \"Payload\"=EXCLUDED.\"Payload\"", c);
        cmd.Parameters.AddWithValue("n", friendlyName); cmd.Parameters.AddWithValue("p", Encrypt(element.ToString(SaveOptions.DisableFormatting)));
        cmd.ExecuteNonQuery();
    }
}
