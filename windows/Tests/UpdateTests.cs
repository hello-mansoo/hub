using System;
using System.IO;
using System.Security.Cryptography;
using Xunit;

namespace Crew.Tests;

public class UpdateTests
{
    [Fact] public void OnlyAHigherNumberIsNewer()
    {
        Assert.True(Updates.Newer("1.10.0", "1.9.9")); Assert.True(Updates.Newer("2.0.0", "1.99.99"));
        foreach (string v in new[] { "1.4.0", "1.3.9", "0.9.9", "1.5", "v1.5.0", "1.5.0/../..", "", "1.5.0-beta", "-1.5.0" }) Assert.False(Updates.Newer(v, "1.4.0"), v);
    }

    [Fact] public void ItLooksOnceAnHour()
    {
        var t = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(Updates.Soon(null, t)); Assert.True(Updates.Soon(t, t)); Assert.True(Updates.Soon(t, t.AddSeconds(3000))); Assert.False(Updates.Soon(t, t.AddSeconds(3595)));
        Assert.False(Updates.Soon(t.AddDays(1), t));  // the clock of the PC was set back
    }

    /// <summary>A release in a folder, signed with a key made for the test</summary>
    [Fact] public void OnlyWhatTheKeyOfTheReleasesSignedIsUsed()
    {
        using var h = new FakeHome(); using var key = new RSACng(2048); using var other = new RSACng(2048);
        string page = Updates.Page, real = Updates.Key, v = Shared.Version, file = h[$@"page\releases\download\v{v}\WinCrew.exe"], old = h[@"page\releases\download\v9.9.9\WinCrew.exe"], note = h[@"page\releases\latest\download\update.txt"];
        foreach (string f in new[] { file, old, note }) Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        byte[] app = File.ReadAllBytes(typeof(Updates).Assembly.Location); File.WriteAllBytes(file, app); File.WriteAllBytes(old, app);
        string Sign(RSA k) => Convert.ToBase64String(k.SignData(app, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        string fetched = Paths.Support + @"\update";
        void Refused(string version, byte[] signature) { Assert.Throws<Updates.Problem>(() => Updates.Fetch(version, signature)); Assert.False(Directory.Exists(fetched)); }
        try
        {
            Updates.Page = new Uri(h["page"]).AbsoluteUri; Updates.Key = Convert.ToBase64String(key.ExportParameters(false).Modulus);
            File.WriteAllText(note, $"{v}\n{Sign(key)}\n"); var (version, signature) = Updates.Latest(); Assert.Equal(v, version);
            string got = Updates.Fetch(version, signature); Assert.Equal(app, File.ReadAllBytes(got));
            Refused(v, Convert.FromBase64String(Sign(other)));
            Refused("9.9.9", signature);  // an older one under a newer name
            byte[] changed = (byte[])app.Clone(); changed[changed.Length / 2] ^= 1; File.WriteAllBytes(file, changed); Refused(v, signature);
            foreach (string bad in new[] { "", "9.9.9", "<html>\nx", "../9.9.9\nAAAA", "9.9.9\n???" }) { File.WriteAllText(note, bad); Assert.Throws<Updates.Problem>(() => Updates.Latest()); }
        }
        finally { Updates.Page = page; Updates.Key = real; Updates.Forget(); }
    }
    [Fact] public void TheKeyOfTheReleasesIsAWholeOne() => Assert.Equal(384, Convert.FromBase64String(Shared.UpdateKey).Length);
}
