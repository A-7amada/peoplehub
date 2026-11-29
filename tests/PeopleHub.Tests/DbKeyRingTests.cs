using System.Xml.Linq;
using PeopleHub.Web.Services;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>Data Protection key ring persisted in PostgreSQL, encrypted with a passphrase from the host environment.</summary>
public class DbKeyRingTests
{
    [Fact] public void PayloadRoundTripsAndIsNotPlainText()
    {
        var ring = new DbKeyRing("Host=unused", "a-long-test-passphrase-001");
        var xml = "<key id=\"1\"><secret>TOPSECRET</secret></key>";
        var enc = ring.Encrypt(xml);
        Assert.DoesNotContain("TOPSECRET", enc); Assert.DoesNotContain("secret", enc);
        Assert.Equal(xml, ring.Decrypt(enc));
        Assert.NotEqual(enc, ring.Encrypt(xml)); // fresh nonce each time
    }
    [Fact] public void WrongPassphraseOrTamperedPayloadIsRejected()
    {
        var a = new DbKeyRing("Host=unused", "a-long-test-passphrase-001"); var b = new DbKeyRing("Host=unused", "another-long-passphrase-002");
        var enc = a.Encrypt("<k/>");
        Assert.ThrowsAny<Exception>(() => b.Decrypt(enc));
        var bytes = Convert.FromBase64String(enc); bytes[^1] ^= 1;
        Assert.ThrowsAny<Exception>(() => a.Decrypt(Convert.ToBase64String(bytes)));
    }
    [PostgresFact] public void KeysSurviveANewInstanceOnPostgres()
    {
        var cs = Environment.GetEnvironmentVariable("TEST_POSTGRES"); if (cs == null) return;
        var name = "k" + Guid.NewGuid().ToString("N");
        new DbKeyRing(cs, "a-long-test-passphrase-001").StoreElement(new XElement("key", new XAttribute("id", name)), name);
        var read = new DbKeyRing(cs, "a-long-test-passphrase-001").GetAllElements();
        Assert.Contains(read, e => (string?)e.Attribute("id") == name);
        using var c = new Npgsql.NpgsqlConnection(cs); c.Open();
        using var d = new Npgsql.NpgsqlCommand("DELETE FROM \"DataProtectionKeys\" WHERE \"FriendlyName\"=@n", c); d.Parameters.AddWithValue("n", name); d.ExecuteNonQuery();
    }
}
