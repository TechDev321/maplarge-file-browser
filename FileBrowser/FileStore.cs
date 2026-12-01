namespace TestProject.FileBrowser {
    public sealed class DownloadFile {
        public DownloadFile(string fullPath, string name) {
            FullPath = fullPath;
            Name = name;
        }

        public string FullPath { get; }
        public string Name { get; }
    }

    /// <summary>
    /// Reads and writes individual files inside the server home directory.
    /// </summary>
    public sealed class FileStore {
        private readonly ServerHome _home;

        public FileStore(ServerHome home) {
            _home = home;
        }

        public DownloadFile Open(string? relativePath) {
            var full = _home.Resolve(relativePath);
            if (Directory.Exists(full)) {
                throw new FileRequestException("The path is not a file.");
            }

            if (!File.Exists(full)) {
                throw new FileNotFoundException();
            }

            return new DownloadFile(full, Path.GetFileName(full));
        }

        public async Task<Entry> SaveAsync(string? directory, string? uploadedName, Stream content, CancellationToken cancellationToken) {
            var name = FileName(uploadedName);
            var folder = _home.Resolve(directory);
            if (!Directory.Exists(folder)) {
                if (File.Exists(folder)) {
                    throw new FileRequestException("The path is not a folder.");
                }

                throw new DirectoryNotFoundException();
            }

            var full = _home.Resolve(RelativeFile(directory, name));
            if (Directory.Exists(full)) {
                throw new FileRequestException("The file name is not allowed.");
            }

            var temporary = full + "." + Guid.NewGuid().ToString("n") + ".upload";
            try {
                await using (var output = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    FileOptions.Asynchronous)) {
                    await content.CopyToAsync(output, cancellationToken);
                }

                File.Move(temporary, full, overwrite: true);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                throw new IOException("The file could not be saved.");
            } finally {
                if (File.Exists(temporary)) {
                    try {
                        File.Delete(temporary);
                    } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                    }
                }
            }

            return FileEntries.Describe(_home, full);
        }

        private static string FileName(string? uploadedName) {
            var name = Path.GetFileName(uploadedName ?? "");
            if (string.IsNullOrWhiteSpace(name) || name is "." or "..") {
                throw new FileRequestException("The file name is not allowed.");
            }

            return name;
        }

        private static string RelativeFile(string? directory, string name) {
            var folder = directory?.Trim().TrimEnd('/', '\\') ?? "";
            if (folder.Length == 0 || folder == ".") {
                return name;
            }

            return folder + "/" + name;
        }
    }
}
