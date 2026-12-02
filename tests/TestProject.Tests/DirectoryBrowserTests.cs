using System.Diagnostics;
using System.Text;
using TestProject.FileBrowser;
using Xunit;

namespace TestProject.Tests {
    public sealed class DirectoryBrowserTests : IDisposable {
        private readonly string _temp = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "browser-" + Guid.NewGuid().ToString("n"))).FullName;

        [Fact]
        public void Browse_returns_names_types_counts_and_file_sizes_for_one_folder() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs", "nested"));
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "b.txt"), "ab");
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "a.txt"), "a");
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "nested", "deep.txt"), "12345");
            var browser = new DirectoryBrowser(home);

            var listing = browser.Browse("docs");

            Assert.Equal("docs", listing.Path);
            Assert.Equal("", listing.Parent);
            Assert.Equal(1, listing.FolderCount);
            Assert.Equal(2, listing.FileCount);
            Assert.Equal(3, listing.TotalSize);
            Assert.False(listing.Truncated);
            Assert.Equal(["nested", "a.txt", "b.txt"], listing.Entries.Select(entry => entry.Name).ToArray());
            Assert.Equal([Entry.Folder, Entry.File, Entry.File], listing.Entries.Select(entry => entry.Type).ToArray());
            Assert.Equal(["docs/nested", "docs/a.txt", "docs/b.txt"], listing.Entries.Select(entry => entry.Path).ToArray());
            Assert.Null(listing.Entries[0].Size);
            Assert.Equal(1, listing.Entries[1].Size);
            Assert.Equal(5, browser.Browse("docs/nested").TotalSize);
        }

        [Fact]
        public void Browse_of_the_home_directory_has_no_parent() {
            var browser = new DirectoryBrowser(ServerHome.Create("home", _temp));

            var listing = browser.Browse(null);

            Assert.Equal("", listing.Path);
            Assert.Null(listing.Parent);
            Assert.Equal(0, listing.FolderCount);
            Assert.Equal(0, listing.FileCount);
            Assert.Equal(0, listing.TotalSize);
        }

        [Fact]
        public void Browse_rejects_a_path_outside_the_home_directory_and_a_file() {
            var home = ServerHome.Create("home", _temp);
            File.WriteAllText(Path.Combine(home.RootPath, "note.txt"), "x");
            var browser = new DirectoryBrowser(home);

            Assert.Throws<HomePathException>(() => browser.Browse("../outside"));
            Assert.Throws<FileRequestException>(() => browser.Browse("note.txt"));
            Assert.Throws<DirectoryNotFoundException>(() => browser.Browse("missing"));
        }

        [Fact]
        public void Browse_stops_at_its_limit() {
            var home = ServerHome.Create("home", _temp);
            for (var i = 0; i < 3; i++) {
                File.WriteAllText(Path.Combine(home.RootPath, i + ".txt"), "x");
            }

            var listing = new DirectoryBrowser(home, browseLimit: 2).Browse(null);

            Assert.Equal(2, listing.Entries.Count);
            Assert.True(listing.Truncated);
            Assert.Equal(0, listing.FolderCount);
            Assert.Equal(3, listing.FileCount);
            Assert.Equal(3, listing.TotalSize);
        }

        [Fact]
        public void Search_finds_files_and_folders_under_the_current_folder_only() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs", "Plans"));
            Directory.CreateDirectory(Path.Combine(home.RootPath, "other"));
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "Plans", "plan.txt"), "x");
            File.WriteAllText(Path.Combine(home.RootPath, "other", "plan.txt"), "yyyy");
            var browser = new DirectoryBrowser(home);

            var listing = browser.Search("docs", "PLAN");

            Assert.Equal("docs", listing.Path);
            Assert.Equal("PLAN", listing.Query);
            Assert.Equal(1, listing.FolderCount);
            Assert.Equal(1, listing.FileCount);
            Assert.Equal(1, listing.TotalSize);
            Assert.Equal(["Plans", "plan.txt"], listing.Entries.Select(entry => entry.Name).ToArray());
            Assert.Equal("docs/Plans/plan.txt", listing.Entries[1].Path);
        }

        [Fact]
        public void Search_with_a_blank_query_does_not_walk_the_tree() {
            var home = ServerHome.Create("home", _temp);
            File.WriteAllText(Path.Combine(home.RootPath, "note.txt"), "x");

            var listing = new DirectoryBrowser(home).Search(null, "  ");

            Assert.Empty(listing.Entries);
            Assert.Equal(0, listing.FileCount);
            Assert.False(listing.Truncated);
        }

        [Fact]
        public void Search_stops_at_its_limit_and_does_not_follow_a_link_outside() {
            var home = ServerHome.Create("home", _temp);
            var outside = Directory.CreateDirectory(Path.Combine(_temp, "home_extra")).FullName;
            File.WriteAllText(Path.Combine(outside, "secret-match.txt"), "outside");
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));
            TestLinks.CreateDirectoryLink(Path.Combine(home.RootPath, "docs", "escape"), outside);
            for (var i = 0; i < 3; i++) {
                File.WriteAllText(Path.Combine(home.RootPath, "docs", "match-" + i + ".txt"), "in");
            }

            var browser = new DirectoryBrowser(home, searchLimit: 2);
            var limited = browser.Search("docs", "match");
            var leaked = browser.Search("docs", "secret");

            Assert.Equal(2, limited.Entries.Count);
            Assert.True(limited.Truncated);
            Assert.Empty(leaked.Entries);
            Assert.Throws<HomePathException>(() => browser.Browse("docs/escape"));
        }

        [Fact]
        public async Task Upload_writes_only_inside_the_chosen_folder() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));
            var store = new FileStore(home);
            await using var content = new MemoryStream(Encoding.UTF8.GetBytes("hello"));

            var saved = await store.SaveAsync("docs", @"..\..\secret.txt", content, CancellationToken.None);

            Assert.Equal("docs/secret.txt", saved.Path);
            Assert.Equal(5, saved.Size);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(home.RootPath, "docs", "secret.txt")));
            Assert.False(File.Exists(Path.Combine(_temp, "secret.txt")));
            await Assert.ThrowsAsync<HomePathException>(() =>
                store.SaveAsync("../home_extra", "nope.txt", new MemoryStream("x"u8.ToArray()), CancellationToken.None));
        }

        [Fact]
        public async Task Upload_saves_document_and_image_types() {
            var home = ServerHome.Create("home", _temp);
            var store = new FileStore(home);
            var samples = new Dictionary<string, byte[]> {
                ["notes.txt"] = "hello"u8.ToArray(),
                ["sheet.csv"] = "a,b\n"u8.ToArray(),
                ["pixel.png"] = [0x89, 0x50, 0x4E, 0x47],
                ["photo.jpg"] = [0xFF, 0xD8, 0xFF, 0xD9],
                ["page.pdf"] = "%PDF-1.4"u8.ToArray(),
                ["brief.docx"] = [0x50, 0x4B, 0x03, 0x04],
                ["book.xls"] = [0xD0, 0xCF, 0x11, 0xE0]
            };

            foreach (var (name, bytes) in samples) {
                var saved = await store.SaveAsync(null, name, new MemoryStream(bytes), CancellationToken.None);
                Assert.Equal(name, saved.Name);
                Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(home.RootPath, name)));
            }

            Assert.Empty(Directory.GetFiles(home.RootPath, "*.upload"));
        }

        [Fact]
        public async Task Upload_waits_when_the_destination_is_briefly_locked() {
            if (!OperatingSystem.IsWindows()) {
                return;
            }

            var home = ServerHome.Create("home", _temp);
            var destination = Path.Combine(home.RootPath, "photo.jpg");
            File.WriteAllBytes(destination, [0xFF, 0xD8]);
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var locked = Task.Run(() => {
                using var held = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.None);
                gate.SetResult();
                Thread.Sleep(250);
            });
            await gate.Task;

            var store = new FileStore(home);
            var saved = await store.SaveAsync(null, "photo.jpg", new MemoryStream([0xFF, 0xD8, 0xFF, 0xD9]), CancellationToken.None);

            await locked;
            Assert.Equal("photo.jpg", saved.Name);
            Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, File.ReadAllBytes(destination));
        }

        [Fact]
        public void Download_opens_a_file_inside_the_home_directory() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "note.txt"), "hello");
            var store = new FileStore(home);

            var file = store.Open("docs/note.txt");

            Assert.Equal(Path.Combine(home.RootPath, "docs", "note.txt"), file.FullPath);
            Assert.Equal("note.txt", file.Name);
            Assert.Throws<HomePathException>(() => store.Open("../secret.txt"));
            Assert.Throws<FileRequestException>(() => store.Open("docs"));
            Assert.Throws<FileNotFoundException>(() => store.Open("missing.txt"));
        }

        public void Dispose() {
            TestLinks.Delete(_temp);
        }
    }

    static class TestLinks {
        public static void CreateDirectoryLink(string link, string target) {
            try {
                Directory.CreateSymbolicLink(link, target);
                return;
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) {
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

        public static void Delete(string path) {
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
                    Delete(entry);
                }

                Directory.Delete(path);
                return;
            }

            File.Delete(path);
        }
    }
}
