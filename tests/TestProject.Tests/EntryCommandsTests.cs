using TestProject.FileBrowser;
using Xunit;

namespace TestProject.Tests {
    public sealed class EntryCommandsTests : IDisposable {
        private readonly string _temp = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "entries-" + Guid.NewGuid().ToString("n"))).FullName;

        [Fact]
        public void Delete_removes_a_file_or_folder_and_leaves_the_rest() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs", "nested"));
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "note.txt"), "hello");
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "nested", "deep.txt"), "x");
            File.WriteAllText(Path.Combine(home.RootPath, "keep.txt"), "keep");
            var commands = new EntryCommands(home);

            commands.Delete("docs/note.txt");
            commands.Delete("docs");

            Assert.False(File.Exists(Path.Combine(home.RootPath, "docs", "note.txt")));
            Assert.False(Directory.Exists(Path.Combine(home.RootPath, "docs")));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(home.RootPath, "keep.txt")));
            Assert.Throws<FileRequestException>(() => commands.Delete(null));
            Assert.Throws<HomePathException>(() => commands.Delete("../outside"));
        }

        [Fact]
        public void Delete_removes_a_link_and_does_not_follow_it() {
            var home = ServerHome.Create("home", _temp);
            var outside = Directory.CreateDirectory(Path.Combine(_temp, "home_extra")).FullName;
            File.WriteAllText(Path.Combine(outside, "secret.txt"), "keep");
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));
            TestLinks.CreateDirectoryLink(Path.Combine(home.RootPath, "docs", "escape"), outside);
            var commands = new EntryCommands(home);

            commands.Delete("docs");

            Assert.False(Directory.Exists(Path.Combine(home.RootPath, "docs")));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(outside, "secret.txt")));
        }

        [Fact]
        public void Move_relocates_a_file_or_folder_and_rejects_an_escape() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs", "nested"));
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "note.txt"), "hello");
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "nested", "deep.txt"), "x");
            var commands = new EntryCommands(home);

            var movedFile = commands.Move("docs/note.txt", "");
            var movedFolder = commands.Move("docs/nested", "");

            Assert.Equal("note.txt", movedFile.Path);
            Assert.Equal("nested", movedFolder.Path);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(home.RootPath, "note.txt")));
            Assert.Equal("x", File.ReadAllText(Path.Combine(home.RootPath, "nested", "deep.txt")));
            Assert.False(File.Exists(Path.Combine(home.RootPath, "docs", "note.txt")));
            Assert.False(Directory.Exists(Path.Combine(home.RootPath, "docs", "nested")));
            Assert.Throws<FileRequestException>(() => commands.Move("note.txt", ""));
            Assert.Throws<HomePathException>(() => commands.Move("note.txt", "../outside"));
            Assert.Throws<FileRequestException>(() => commands.Move("docs", "docs"));
        }

        [Fact]
        public void Move_moves_a_link_without_moving_its_target() {
            var home = ServerHome.Create("home", _temp);
            var outside = Directory.CreateDirectory(Path.Combine(_temp, "home_extra")).FullName;
            File.WriteAllText(Path.Combine(outside, "secret.txt"), "keep");
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));
            TestLinks.CreateDirectoryLink(Path.Combine(home.RootPath, "docs", "escape"), outside);
            var commands = new EntryCommands(home);

            var moved = commands.Move("docs/escape", "");

            Assert.Equal("escape", moved.Path);
            var attributes = File.GetAttributes(Path.Combine(home.RootPath, "escape"));
            Assert.True((attributes & FileAttributes.ReparsePoint) != 0);
            Assert.False(Directory.Exists(Path.Combine(home.RootPath, "docs", "escape")));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(outside, "secret.txt")));
        }

        [Fact]
        public void Copy_duplicates_a_file_or_folder_and_keeps_the_source() {
            var home = ServerHome.Create("home", _temp);
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs", "nested"));
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "note.txt"), "hello");
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "nested", "deep.txt"), "x");
            var commands = new EntryCommands(home);

            var copiedFile = commands.Copy("docs/note.txt", "");
            var copiedFolder = commands.Copy("docs", "");
            var sameFolder = commands.Copy("docs/note.txt", "docs");

            Assert.Equal("note.txt", copiedFile.Path);
            Assert.Equal(5, copiedFile.Size);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(home.RootPath, "note.txt")));
            Assert.Equal("hello", File.ReadAllText(Path.Combine(home.RootPath, "docs", "note.txt")));
            Assert.Equal("docs - copy", copiedFolder.Path);
            Assert.Equal("x", File.ReadAllText(Path.Combine(home.RootPath, "docs - copy", "nested", "deep.txt")));
            Assert.Equal("docs/note - copy.txt", sameFolder.Path);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(home.RootPath, "docs", "note - copy.txt")));
            Assert.Throws<FileRequestException>(() => commands.Copy("docs", "docs/nested"));
            Assert.Throws<FileRequestException>(() => commands.Copy("docs/note.txt", ""));
            Assert.Throws<HomePathException>(() => commands.Copy("docs/note.txt", "../outside"));
        }

        [Fact]
        public void Copy_refuses_a_link_and_does_not_follow_it() {
            var home = ServerHome.Create("home", _temp);
            var outside = Directory.CreateDirectory(Path.Combine(_temp, "home_extra")).FullName;
            File.WriteAllText(Path.Combine(outside, "secret.txt"), "keep");
            Directory.CreateDirectory(Path.Combine(home.RootPath, "docs"));
            File.WriteAllText(Path.Combine(home.RootPath, "docs", "note.txt"), "hello");
            TestLinks.CreateDirectoryLink(Path.Combine(home.RootPath, "docs", "escape"), outside);
            var commands = new EntryCommands(home);

            Assert.Throws<FileRequestException>(() => commands.Copy("docs", ""));

            Assert.False(Directory.Exists(Path.Combine(home.RootPath, "docs - copy")));
            Assert.Equal("hello", File.ReadAllText(Path.Combine(home.RootPath, "docs", "note.txt")));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(outside, "secret.txt")));
            Assert.Throws<FileRequestException>(() => commands.Copy("docs/escape", ""));
        }

        public void Dispose() {
            TestLinks.Delete(_temp);
        }
    }
}
