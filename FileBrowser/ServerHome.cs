namespace TestProject.FileBrowser {
    /// <summary>
    /// The single root for every file the API reads or writes.
    /// Callers pass a relative path. <see cref="Resolve"/> returns a full path
    /// inside this root, or throws. Use that returned path for the actual I/O.
    /// </summary>
    public sealed class ServerHome {
        public string RootPath { get; }

        private ServerHome(string rootPath) {
            RootPath = rootPath;
        }

        public static ServerHome Create(string? homeDirectory, string basePath) {
            if (string.IsNullOrWhiteSpace(homeDirectory)) {
                throw new InvalidOperationException(
                    "FileBrowser:HomeDirectory must be set. It is the only directory the API may read or write.");
            }

            if (string.IsNullOrWhiteSpace(basePath)) {
                throw new ArgumentException("A base path is required to resolve a relative home directory.", nameof(basePath));
            }

            string full;
            try {
                full = Path.GetFullPath(homeDirectory.Trim(), Path.GetFullPath(basePath));
            } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
                throw new InvalidOperationException("FileBrowser:HomeDirectory is not a valid path.", ex);
            }

            if (File.Exists(full)) {
                throw new InvalidOperationException("FileBrowser:HomeDirectory must be a directory, not a file.");
            }

            try {
                Directory.CreateDirectory(full);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                throw new InvalidOperationException(
                    $"FileBrowser:HomeDirectory could not be created or opened: {full}", ex);
            }

            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) {
                var target = new DirectoryInfo(full).ResolveLinkTarget(returnFinalTarget: true);
                if (target is null || !target.Exists || (target.Attributes & FileAttributes.Directory) == 0) {
                    throw new InvalidOperationException(
                        "FileBrowser:HomeDirectory could not be resolved to a directory.");
                }

                full = target.FullName;
            }

            return new ServerHome(NormalizeDirectory(full));
        }

        /// <summary>
        /// Map a relative path onto <see cref="RootPath"/>.
        /// Null, empty, and "." are the home directory itself.
        /// A link is resolved to its target, which must also stay inside this root.
        /// </summary>
        public string Resolve(string? relativePath) {
            return Walk(relativePath, followFinalLink: true);
        }

        /// <summary>
        /// Path of the named entry. A final link is the link itself, not its target,
        /// so the entry can be deleted or moved without changing the target.
        /// </summary>
        public string ResolveEntry(string? relativePath) {
            return Walk(relativePath, followFinalLink: false);
        }

        private string Walk(string? relativePath, bool followFinalLink) {
            if (relativePath is not null && relativePath.Contains('\0')) {
                throw new HomePathException("The path is not allowed.");
            }

            relativePath = relativePath?.Trim() ?? "";
            if (relativePath.Length == 0 || relativePath == ".") {
                return RootPath;
            }

            if (Path.IsPathRooted(relativePath)) {
                throw new HomePathException("The path must stay inside the server home directory.");
            }

            // Walk each segment. Collapsing ".." first would hide a link that
            // points outside: "link/../secret" is still inside lexically, but
            // the walk leaves the home directory.
            var segments = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
            var current = RootPath;

            for (var i = 0; i < segments.Length; i++) {
                var segment = segments[i];
                if (segment == ".") {
                    continue;
                }

                if (segment == "..") {
                    var parent = Path.GetDirectoryName(current);
                    if (parent is null || !IsInsideOrEqual(parent)) {
                        throw new HomePathException("The path must stay inside the server home directory.");
                    }

                    current = NormalizeDirectory(parent);
                    continue;
                }

                if (!IsSafeSegment(segment)) {
                    throw new HomePathException("The path is not allowed.");
                }

                var next = Path.Combine(current, segment);
                if (!TryGetAttributes(next, out var attributes)) {
                    current = next;
                    continue;
                }

                var last = i == segments.Length - 1;
                if ((attributes & FileAttributes.ReparsePoint) != 0 && !(last && !followFinalLink)) {
                    next = ResolveFinalTarget(next);
                } else {
                    next = Path.GetFullPath(next);
                }

                if (!IsInsideOrEqual(next)) {
                    throw new HomePathException("The path must stay inside the server home directory.");
                }

                current = NormalizeDirectory(next);
            }

            if (!IsInsideOrEqual(current)) {
                throw new HomePathException("The path must stay inside the server home directory.");
            }

            return Path.GetFullPath(current);
        }

        /// <summary>
        /// Relative path from the home directory, using '/' separators.
        /// The home directory itself is an empty string.
        /// </summary>
        public string ToRelative(string fullPath) {
            if (string.IsNullOrWhiteSpace(fullPath) || !IsInsideOrEqual(fullPath)) {
                throw new HomePathException("The path must stay inside the server home directory.");
            }

            var relative = Path.GetRelativePath(RootPath, Path.GetFullPath(fullPath));
            if (relative == ".") {
                return "";
            }

            return relative.Replace(Path.DirectorySeparatorChar, '/');
        }

        private static bool IsSafeSegment(string segment) {
            // Windows ignores trailing spaces and dots, so "file.txt." is "file.txt"
            // and ".. " can be treated as "..".
            var trimmed = segment.TrimEnd(' ', '.');
            if (trimmed.Length == 0 || trimmed is "." or ".." || trimmed.Length != segment.Length) {
                return false;
            }

            return segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static bool TryGetAttributes(string path, out FileAttributes attributes) {
            try {
                attributes = File.GetAttributes(path);
                return true;
            } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
                attributes = default;
                return false;
            }
        }

        private static string ResolveFinalTarget(string path) {
            var attributes = File.GetAttributes(path);
            FileSystemInfo info = (attributes & FileAttributes.Directory) != 0
                ? new DirectoryInfo(path)
                : new FileInfo(path);

            FileSystemInfo target;
            try {
                target = info.ResolveLinkTarget(returnFinalTarget: true)
                    ?? throw new HomePathException("The path must stay inside the server home directory.");
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                throw new HomePathException("The path must stay inside the server home directory.");
            }

            return Path.GetFullPath(target.FullName);
        }

        private bool IsInsideOrEqual(string candidate) {
            string full;
            try {
                full = Path.GetFullPath(candidate);
            } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
                return false;
            }

            var relative = Path.GetRelativePath(RootPath, full);
            if (relative == ".") {
                return true;
            }

            // Another drive or UNC root comes back as an absolute path.
            if (Path.IsPathRooted(relative)) {
                return false;
            }

            return relative != ".."
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
        }

        private static string NormalizeDirectory(string path) {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full);
            if (root is not null && string.Equals(full, root, PathComparison)) {
                return full;
            }

            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static StringComparison PathComparison =>
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    }
}
