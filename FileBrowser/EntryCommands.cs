namespace TestProject.FileBrowser {
    /// <summary>
    /// Deletes, moves, and copies files and folders inside the server home directory.
    /// A link is removed or moved as a link and is never followed. Links cannot be copied.
    /// </summary>
    public sealed class EntryCommands {
        private readonly ServerHome _home;

        public EntryCommands(ServerHome home) {
            _home = home;
        }

        public void Delete(string? relativePath) {
            DeleteEntry(RequireItem(relativePath));
        }

        public Entry Move(string? relativePath, string? destination) {
            var source = RequireItem(relativePath);
            var destDir = RequireFolder(destination);
            if (SameFolder(source, destDir)) {
                throw new FileRequestException("The item is already in this folder.");
            }

            RejectInsideItself(source, destDir, "A folder cannot be moved into itself.");
            var dest = Destination(destDir, Path.GetFileName(source));
            if (IsDirectory(source)) {
                Directory.Move(source, dest);
            } else {
                File.Move(source, dest);
            }

            return FileEntries.Describe(_home, dest);
        }

        public Entry Copy(string? relativePath, string? destination) {
            var source = RequireItem(relativePath);
            var destDir = RequireFolder(destination);
            RejectInsideItself(source, destDir, "A folder cannot be copied into itself.");
            var directory = IsDirectory(source);
            var name = Path.GetFileName(source);
            if (SameFolder(source, destDir)) {
                name = UniqueName(destDir, name, directory);
            }

            var dest = Destination(destDir, name);
            CopyEntry(source, dest);
            return FileEntries.Describe(_home, dest);
        }

        private string RequireItem(string? relativePath) {
            var full = _home.ResolveEntry(relativePath);
            if (_home.ToRelative(full).Length == 0) {
                throw new FileRequestException("The home folder cannot be changed.");
            }

            if (!Exists(full)) {
                throw new FileNotFoundException();
            }

            return full;
        }

        private string RequireFolder(string? relativePath) {
            var full = _home.Resolve(relativePath);
            if (Directory.Exists(full)) {
                return full;
            }

            if (File.Exists(full)) {
                throw new FileRequestException("The path is not a folder.");
            }

            throw new DirectoryNotFoundException();
        }

        private string Destination(string destDir, string name) {
            if (name.Length == 0 || name is "." or ".." || name.IndexOfAny(['/', '\\']) >= 0) {
                throw new FileRequestException("The file name is not allowed.");
            }

            var dest = Path.Combine(destDir, name);
            _home.ToRelative(dest);
            if (Exists(dest)) {
                throw new FileRequestException("An item with that name already exists.");
            }

            return dest;
        }

        private void CopyEntry(string source, string dest) {
            if (IsLink(source)) {
                throw new FileRequestException("Links cannot be copied.");
            }

            if (!IsDirectory(source)) {
                try {
                    File.Copy(source, dest, overwrite: false);
                } catch {
                    if (Exists(dest)) {
                        try {
                            File.Delete(dest);
                        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                        }
                    }

                    throw;
                }

                return;
            }

            Directory.CreateDirectory(dest);
            try {
                foreach (var child in Directory.EnumerateFileSystemEntries(source)) {
                    CopyEntry(child, Path.Combine(dest, Path.GetFileName(child)));
                }
            } catch {
                try {
                    DeleteEntry(dest);
                } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                }

                throw;
            }
        }

        private static void DeleteEntry(string full) {
            if (IsLink(full) || !IsDirectory(full)) {
                if (IsDirectory(full)) {
                    Directory.Delete(full);
                } else {
                    File.Delete(full);
                }

                return;
            }

            foreach (var child in Directory.GetFileSystemEntries(full)) {
                DeleteEntry(child);
            }

            Directory.Delete(full);
        }

        private void RejectInsideItself(string source, string destDir, string message) {
            if (!IsDirectory(source)) {
                return;
            }

            if (IsSameOrInside(source, destDir)) {
                throw new FileRequestException(message);
            }
        }

        private bool SameFolder(string sourceFull, string destDir) {
            var parent = Path.GetDirectoryName(sourceFull);
            if (parent is null) {
                return false;
            }

            var comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return string.Equals(_home.ToRelative(parent), _home.ToRelative(destDir), comparison);
        }

        private string UniqueName(string directory, string name, bool directoryEntry) {
            for (var n = 1; n < 1000; n++) {
                var candidate = CopyName(name, directoryEntry, n);
                if (!Exists(Path.Combine(directory, candidate))) {
                    return candidate;
                }
            }

            throw new FileRequestException("An item with that name already exists.");
        }

        private static string CopyName(string name, bool directory, int n) {
            var suffix = n == 1 ? " - copy" : " - copy " + n;
            if (directory) {
                return name + suffix;
            }

            var extension = Path.GetExtension(name);
            if (extension.Length == 0) {
                return name + suffix;
            }

            return Path.GetFileNameWithoutExtension(name) + suffix + extension;
        }

        private static bool IsSameOrInside(string parent, string candidate) {
            var relative = Path.GetRelativePath(Path.GetFullPath(parent), Path.GetFullPath(candidate));
            if (relative == ".") {
                return true;
            }

            if (Path.IsPathRooted(relative)) {
                return false;
            }

            return relative != ".."
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
        }

        private static bool IsDirectory(string path) {
            return (File.GetAttributes(path) & FileAttributes.Directory) != 0;
        }

        private static bool IsLink(string path) {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }

        private static bool Exists(string path) {
            try {
                File.GetAttributes(path);
                return true;
            } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
                return false;
            }
        }
    }
}
