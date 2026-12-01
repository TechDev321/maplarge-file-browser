using System.Diagnostics;
using TestProject.FileBrowser;
using Xunit;

namespace TestProject.Tests {
    public sealed class ServerHomeTests : IDisposable {
        private readonly string _temp = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "server-home-" + Guid.NewGuid().ToString("n"))).FullName;

        [Fact]
        public void Create_resolves_a_relative_home_against_the_base_path() {
            var home = ServerHome.Create("home", _temp);

            Assert.Equal(Path.Combine(_temp, "home"), home.RootPath);
            Assert.True(Directory.Exists(home.RootPath));
        }

        [Fact]
        public void Create_accepts_an_absolute_home_directory() {
            var configured = Path.Combine(_temp, "absolute-home");
            var home = ServerHome.Create(configured, Path.Combine(_temp, "does-not-matter"));

            Assert.Equal(configured, home.RootPath);
            Assert.True(Directory.Exists(configured));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Create_requires_the_home_directory_setting(string? configured) {
            var ex = Assert.Throws<InvalidOperationException>(() => ServerHome.Create(configured, _temp));

            Assert.Contains("FileBrowser:HomeDirectory", ex.Message);
        }

        [Fact]
        public void Create_rejects_a_file_as_the_home_directory() {
            var file = Path.Combine(_temp, "not-a-directory");
            File.WriteAllText(file, "x");

            Assert.Throws<InvalidOperationException>(() => ServerHome.Create(file, _temp));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(".")]
        [InlineData("./.")]
        public void Resolve_treats_an_empty_path_as_the_home_directory(string? relativePath) {
            var home = ServerHome.Create("home", _temp);

            Assert.Equal(home.RootPath, home.Resolve(relativePath));
        }

        [Fact]
        public void Resolve_keeps_a_nested_relative_path_inside_the_home_directory() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));
            var expected = Path.Combine(home.RootPath, "docs", "a.txt");
            File.WriteAllText(expected, "hello");

            var resolved = home.Resolve(@"docs\a.txt");

            Assert.Equal(expected, resolved);
            Assert.Equal("docs/a.txt", home.ToRelative(resolved));
        }

        [Fact]
        public void Resolve_allows_a_file_that_does_not_exist_yet_when_it_stays_inside() {
            var home = ServerHome.Create("home", _temp);

            var resolved = home.Resolve("incoming/upload.txt");

            Assert.Equal(Path.Combine(home.RootPath, "incoming", "upload.txt"), resolved);
            Assert.StartsWith(home.RootPath + Path.DirectorySeparatorChar, resolved);
        }

        [Fact]
        public void Resolve_allows_parent_segments_that_remain_inside() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));

            Assert.Equal(
                Path.Combine(home.RootPath, "note.txt"),
                home.Resolve("docs/../note.txt"));
        }

        [Theory]
        [InlineData("..")]
        [InlineData("../outside.txt")]
        [InlineData("docs/../../outside.txt")]
        [InlineData("docs/../../../outside.txt")]
        public void Resolve_rejects_paths_that_climb_out_of_the_home_directory(string relativePath) {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));

            Assert.Throws<HomePathException>(() => home.Resolve(relativePath));
        }

        [Fact]
        public void Resolve_rejects_a_sibling_whose_name_starts_with_the_home_directory_name() {
            var home = ServerHome.Create("home", _temp);
            var sibling = Path.Combine(_temp, "home_extra");
            Directory.CreateDirectory(sibling);
            File.WriteAllText(Path.Combine(sibling, "secret.txt"), "no");

            Assert.Throws<HomePathException>(() => home.Resolve("../home_extra/secret.txt"));
            Assert.Throws<HomePathException>(() => home.Resolve(@"..\home_extra\secret.txt"));
        }

        [Fact]
        public void Resolve_rejects_absolute_paths_even_when_they_point_inside_the_home_directory() {
            var home = ServerHome.Create("home", _temp);
            var inside = Path.Combine(home.RootPath, "note.txt");

            Assert.Throws<HomePathException>(() => home.Resolve(inside));
            Assert.Throws<HomePathException>(() => home.Resolve(Path.GetPathRoot(home.RootPath) + "Windows"));
        }

        [Theory]
        [InlineData("a.txt.")]
        [InlineData("docs/a.txt /secret")]
        [InlineData("...")]
        [InlineData("foo:bar")]
        [InlineData("bad\0name")]
        [InlineData("*.txt")]
        public void Resolve_rejects_segments_that_alias_another_path(string relativePath) {
            var home = ServerHome.Create("home", _temp);

            Assert.Throws<HomePathException>(() => home.Resolve(relativePath));
        }

        [Fact]
        public void ToRelative_rejects_a_path_outside_the_home_directory() {
            var home = ServerHome.Create("home", _temp);
            var outside = Path.Combine(_temp, "home_extra", "secret.txt");

            Assert.Throws<HomePathException>(() => home.ToRelative(outside));
            Assert.Equal("", home.ToRelative(home.RootPath));
        }

        [Fact]
        public void Resolve_rejects_a_link_whose_target_is_outside_the_home_directory() {
            var home = ServerHome.Create("home", _temp);
            var outside = Directory.CreateDirectory(Path.Combine(_temp, "home_extra")).FullName;
            File.WriteAllText(Path.Combine(outside, "secret.txt"), "no");
            CreateDirectoryLink(Path.Combine(home.RootPath, "escape"), outside);

            Assert.Throws<HomePathException>(() => home.Resolve("escape"));
            Assert.Throws<HomePathException>(() => home.Resolve("escape/secret.txt"));
            Assert.Throws<HomePathException>(() => home.Resolve("escape/../note.txt"));
            Assert.Equal(Path.Combine(home.RootPath, "escape"), home.ResolveEntry("escape"));
        }

        [Fact]
        public void Resolve_follows_a_link_that_stays_inside_the_home_directory() {
            var home = ServerHome.Create("home", _temp);
            var real = Directory.CreateDirectory(Path.Combine(home.RootPath, "real")).FullName;
            var note = Path.Combine(real, "note.txt");
            File.WriteAllText(note, "ok");
            CreateDirectoryLink(Path.Combine(home.RootPath, "alias"), real);

            Assert.Equal(note, home.Resolve("alias/note.txt"));
        }

        [Fact]
        public void Resolve_rejects_a_file_link_that_points_outside_the_home_directory() {
            var home = ServerHome.Create("home", _temp);
            var secret = Path.Combine(_temp, "secret.txt");
            File.WriteAllText(secret, "no");
            // A file symbolic link needs Developer Mode or an elevated process.
            if (!TryFileLink(Path.Combine(home.RootPath, "leak.txt"), secret)) {
                return;
            }

            Assert.Throws<HomePathException>(() => home.Resolve("leak.txt"));
        }

        [Fact]
        public void Appsettings_has_one_home_directory() {
            using var doc = System.Text.Json.JsonDocument.Parse(
                File.ReadAllText(Path.Combine(RepoRoot(), "appsettings.json")));

            var setting = Assert.Single(doc.RootElement.GetProperty("FileBrowser").EnumerateObject());

            Assert.Equal("HomeDirectory", setting.Name);
            Assert.False(string.IsNullOrWhiteSpace(setting.Value.GetString()));
        }

        [Fact]
        public void Resolve_drops_surrounding_whitespace_so_the_name_cannot_alias_another_file() {
            var home = ServerHome.Create("home", _temp);

            Assert.Equal(home.Resolve("a.txt"), home.Resolve("  a.txt  "));
        }

        [Fact]
        public void Create_uses_the_real_directory_when_the_configured_home_is_a_link() {
            var real = Directory.CreateDirectory(Path.Combine(_temp, "real-home")).FullName;
            var link = Path.Combine(_temp, "link-home");
            CreateDirectoryLink(link, real);

            var home = ServerHome.Create(link, _temp);

            Assert.Equal(real, home.RootPath);
        }

        public void Dispose() {
            DeleteWithoutFollowingLinks(_temp);
        }

        private static void CreateDirectoryLink(string link, string target) {
            try {
                Directory.CreateSymbolicLink(link, target);
                return;
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) {
                // A directory junction does not need the privilege a symbolic link needs.
            }

            var process = new Process {
                StartInfo = new ProcessStartInfo {
                    FileName = "cmd.exe",
                    Arguments = $"/c mklink /J \"{link}\" \"{target}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };
            process.Start();
            process.WaitForExit();
            if (process.ExitCode != 0 || !Directory.Exists(link)) {
                throw new InvalidOperationException("Could not create a directory link inside the test home.");
            }
        }

        private static bool TryFileLink(string link, string target) {
            try {
                File.CreateSymbolicLink(link, target);
                return true;
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) {
                return false;
            }
        }

        private static void DeleteWithoutFollowingLinks(string path) {
            if (!File.Exists(path) && !Directory.Exists(path)) {
                return;
            }

            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0) {
                if ((attributes & FileAttributes.Directory) != 0) {
                    Directory.Delete(path);
                } else {
                    File.Delete(path);
                }

                return;
            }

            if ((attributes & FileAttributes.Directory) != 0) {
                foreach (var entry in Directory.GetFileSystemEntries(path)) {
                    DeleteWithoutFollowingLinks(entry);
                }

                Directory.Delete(path);
                return;
            }

            File.Delete(path);
        }

        private static string RepoRoot() {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TestProject.sln"))) {
                dir = dir.Parent;
            }

            if (dir is null) {
                throw new InvalidOperationException("Could not find the repository root.");
            }

            return dir.FullName;
        }
    }
}
