using System.Text;
using AlbionDpsMeter.Core.Update;

namespace AlbionDpsMeter.Core.Tests;

public class UpdateLogicTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"lilium-update-{Guid.NewGuid():N}");

    public UpdateLogicTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    [Theory]
    [InlineData("v0.2.0", "0.2.0")]
    [InlineData("V1.10.3", "1.10.3")]
    [InlineData("0.3", "0.3.0")]
    [InlineData("v0.4.0-beta.1", "0.4.0")]
    [InlineData(" v2.0.1+build ", "2.0.1")]
    public void Versions_are_parsed_from_tags(string tag, string expected)
    {
        Assert.Equal(Version.Parse(expected), UpdateLogic.ParseVersion(tag));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v")]
    public void Unreadable_tags_give_null(string? tag) => Assert.Null(UpdateLogic.ParseVersion(tag));

    [Fact]
    public void Assembly_version_with_four_parts_equals_three_part_tag()
    {
        var current = new Version(0, 2, 0, 0);
        Assert.False(UpdateLogic.IsNewer(current, new Version(0, 2, 0)));
        Assert.True(UpdateLogic.IsNewer(current, new Version(0, 2, 1)));
        Assert.True(UpdateLogic.IsNewer(current, new Version(0, 10, 0)));
        Assert.False(UpdateLogic.IsNewer(current, new Version(0, 1, 9)));
    }

    [Fact]
    public void Release_json_is_parsed()
    {
        var release = UpdateLogic.ParseRelease("""
            {
              "tag_name": "v0.3.0", "html_url": "https://github.com/x/y/releases/tag/v0.3.0",
              "body": "Notes", "draft": false, "prerelease": false,
              "assets": [
                { "name": "LiliumDpsMeter-win-x64.zip", "browser_download_url": "https://example/zip" },
                { "name": "LiliumDpsMeter-win-x64.zip.sha256", "browser_download_url": "https://example/sha" },
                { "name": "broken" }
              ]
            }
            """)!;

        Assert.Equal(new Version(0, 3, 0), release.Version);
        Assert.Equal("v0.3.0", release.Tag);
        Assert.Equal("Notes", release.Notes);
        Assert.Equal(2, release.Assets.Count);
        Assert.Equal("https://example/zip", release.Asset(UpdateLogic.AssetName)?.DownloadUrl);
        Assert.Equal("https://example/sha", release.Asset(UpdateLogic.ChecksumAssetName)?.DownloadUrl);
        Assert.Null(release.Asset("autre.zip"));
    }

    [Theory]
    [InlineData("""{ "tag_name": "v1.0.0", "draft": true }""")]
    [InlineData("""{ "tag_name": "v1.0.0", "prerelease": true }""")]
    [InlineData("""{ "tag_name": "nightly" }""")]
    [InlineData("""{ "message": "Not Found" }""")]
    [InlineData("[]")]
    public void Drafts_prereleases_and_errors_are_ignored(string json) => Assert.Null(UpdateLogic.ParseRelease(json));

    [Fact]
    public void Checksum_file_formats()
    {
        var hash = new string('a', 32) + new string('F', 32);
        Assert.Equal(hash.ToLowerInvariant(), UpdateLogic.ParseChecksum(hash));
        Assert.Equal(hash.ToLowerInvariant(), UpdateLogic.ParseChecksum($"{hash}  LiliumDpsMeter-win-x64.zip\r\n"));
        Assert.Null(UpdateLogic.ParseChecksum("abc"));
        Assert.Null(UpdateLogic.ParseChecksum(new string('z', 64)));
        Assert.Null(UpdateLogic.ParseChecksum(""));
    }

    [Fact]
    public void Sha256_matches_known_value()
    {
        var file = Path.Combine(_root, "abc.txt");
        File.WriteAllText(file, "abc", new UTF8Encoding(false));
        const string abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        Assert.True(UpdateLogic.ChecksumMatches(file, abc));
        Assert.True(UpdateLogic.ChecksumMatches(file, abc.ToUpperInvariant()));
        Assert.False(UpdateLogic.ChecksumMatches(file, new string('0', 64)));
    }

    [Fact]
    public void Files_are_replaced_and_old_ones_kept_aside()
    {
        var app = Dir("app");
        var update = Dir("update");
        File.WriteAllText(Path.Combine(app, "LiliumDpsMeter.exe"), "v1");
        File.WriteAllText(Path.Combine(app, "settings-unrelated.txt"), "garder");
        File.WriteAllText(Path.Combine(app, "LiliumDpsMeter.exe.old"), "très vieux");
        File.WriteAllText(Path.Combine(update, "LiliumDpsMeter.exe"), "v2");
        File.WriteAllText(Path.Combine(update, "nouveau.pdb"), "pdb");

        UpdateLogic.ReplaceFiles(update, app);

        Assert.Equal("v2", File.ReadAllText(Path.Combine(app, "LiliumDpsMeter.exe")));
        Assert.Equal("v1", File.ReadAllText(Path.Combine(app, "LiliumDpsMeter.exe.old")));
        Assert.Equal("pdb", File.ReadAllText(Path.Combine(app, "nouveau.pdb")));
        Assert.Equal("garder", File.ReadAllText(Path.Combine(app, "settings-unrelated.txt")));

        Assert.Equal(new[] { "LiliumDpsMeter.exe.old" }, File.ReadAllLines(Path.Combine(app, UpdateLogic.CleanupManifest)));

        File.WriteAllText(Path.Combine(app, "photo.jpg.old"), "pas à nous");
        Assert.Equal(1, UpdateLogic.CleanupOldFiles(app));
        Assert.False(File.Exists(Path.Combine(app, "LiliumDpsMeter.exe.old")));
        Assert.True(File.Exists(Path.Combine(app, "LiliumDpsMeter.exe")));
        Assert.True(File.Exists(Path.Combine(app, "photo.jpg.old")));
        Assert.False(File.Exists(Path.Combine(app, UpdateLogic.CleanupManifest)));
        Assert.Equal(0, UpdateLogic.CleanupOldFiles(app));
    }

    [Fact]
    public void Cleanup_ignores_suspicious_manifest_lines()
    {
        var app = Dir("app3");
        var outside = Path.Combine(_root, "dehors.old");
        File.WriteAllText(outside, "x");
        File.WriteAllText(Path.Combine(app, "notes.txt"), "x");
        File.WriteAllLines(Path.Combine(app, UpdateLogic.CleanupManifest), new[] { "..\\dehors.old", "../dehors.old", "notes.txt", outside });

        Assert.Equal(0, UpdateLogic.CleanupOldFiles(app));
        Assert.True(File.Exists(outside));
        Assert.True(File.Exists(Path.Combine(app, "notes.txt")));
    }

    [Fact]
    public void Failed_replacement_restores_previous_files()
    {
        if (!OperatingSystem.IsWindows()) return; // le verrou exclusif ne bloque la suppression que sous Windows
        var app = Dir("app2");
        var update = Dir("update2");
        File.WriteAllText(Path.Combine(app, "a.txt"), "ancien a");
        File.WriteAllText(Path.Combine(update, "a.txt"), "nouveau a");
        File.WriteAllText(Path.Combine(update, "b.txt"), "nouveau b");
        // b.txt existe dans la cible et son .old est verrouillé : impossible à remplacer.
        File.WriteAllText(Path.Combine(app, "b.txt"), "ancien b");
        File.WriteAllText(Path.Combine(app, "b.txt.old"), "verrou");

        using (File.Open(Path.Combine(app, "b.txt.old"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => UpdateLogic.ReplaceFiles(update, app));
        }

        Assert.Equal("ancien a", File.ReadAllText(Path.Combine(app, "a.txt")));
        Assert.Equal("ancien b", File.ReadAllText(Path.Combine(app, "b.txt")));
    }
}
