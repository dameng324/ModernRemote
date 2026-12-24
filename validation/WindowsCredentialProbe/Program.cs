using ModernRemote.Storage;
using Windows.Security.Credentials.UI;

var credentials = new WindowsCredentials(() => 0);
var id = Guid.NewGuid();
const string original = "Synthetic credential 世界 🔒";
const string replacement = " Synthetic replacement ";

try
{
    Require(credentials.Read(id) is null, "new identifier has no stored credential");
    credentials.Save(id, original);
    Require(credentials.Read(id) == original, "Unicode password round trip");
    credentials.Save(id, replacement);
    Require(credentials.Read(id) == replacement, "replacement preserves surrounding whitespace");

    try
    {
        credentials.Save(id, new string('x', 1281));
        throw new InvalidOperationException("Oversized credential was accepted");
    }
    catch (ArgumentException) { }
    Require(credentials.Read(id) == replacement, "rejected write preserves stored password");

    credentials.Delete(id);
    credentials.Delete(id);
    Require(credentials.Read(id) is null, "deletion and repeated deletion");
    credentials.Save(id, original);
    Require(credentials.Read(id) == original, "re-entry after deleting a credential");
    Require(await credentials.VerifyAsync("Synthetic verification", CancellationToken.None) == CredentialVerification.Unavailable,
        "verification requires a desktop owner window");
    Console.WriteLine("PASS Windows Credential Manager round trip, replacement, deletion and re-entry");
    Console.WriteLine($"Windows Hello availability: {await UserConsentVerifier.CheckAvailabilityAsync()}");
}
finally { credentials.Delete(id); }

static void Require(bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException(description);
}
