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

            // Keep the original extension out of the temporary name. Scanners lock
            // ".docx" and ".pdf" while they are open, and that lock is what made the rename fail.
            var temporary = Path.Combine(
                Path.GetDirectoryName(full) ?? full,
                Guid.NewGuid().ToString("n") + ".upload");
            try {
                var output = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.Read | FileShare.Delete,
                    bufferSize: 81920,
                    FileOptions.Asynchronous);
                try {
                    await content.CopyToAsync(output, cancellationToken);
                    await output.FlushAsync(cancellationToken);
                } finally {
                    // Dispose synchronously. DisposeAsync can return before Windows releases the handle.
                    output.Dispose();
                }

                await MoveReplacingAsync(temporary, full, cancellationToken);
            } catch (BadHttpRequestException) {
                // The body was still being read. This is a request limit, not a disk error.
                throw;
            } catch (IOException ex) {
                throw new IOException(DescribeStorageFailure(ex));
            } catch (UnauthorizedAccessException ex) {
                throw new IOException(DescribeStorageFailure(ex));
            } finally {
                await DeleteQuietlyAsync(temporary);
            }

            return FileEntries.Describe(_home, full);
        }

        private static async Task MoveReplacingAsync(string source, string destination, CancellationToken cancellationToken) {
            const int attempts = 30;
            for (var attempt = 1; ; attempt++) {
                try {
                    File.Move(source, destination, overwrite: true);
                    return;
                } catch (Exception ex) when (IsTransientLock(ex, destination) && attempt < attempts) {
                    await Task.Delay(100, cancellationToken);
                }
            }
        }

        private static async Task DeleteQuietlyAsync(string path) {
            for (var attempt = 1; attempt <= 5 && File.Exists(path); attempt++) {
                try {
                    File.Delete(path);
                    return;
                } catch (Exception ex) when (IsTransientLock(ex, path) && attempt < 5) {
                    await Task.Delay(100);
                } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                    return;
                }
            }
        }

        private static bool IsTransientLock(Exception exception, string path) {
            if (exception is not (IOException or UnauthorizedAccessException)) {
                return false;
            }

            // 32 and 33 are sharing and lock violations. Windows also reports a locked
            // destination as access denied (5). A read-only file is a real denial, not a brief lock.
            var code = exception.HResult & 0xFFFF;
            if (code is 32 or 33) {
                return true;
            }

            if (code != 5) {
                return false;
            }

            try {
                return !File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReadOnly) == 0;
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                return true;
            }
        }

        private static string DescribeStorageFailure(Exception exception) {
            // Win32 codes. The original message usually contains the full path, so it is not shown.
            return (exception.HResult & 0xFFFF) switch {
                5 => "The file could not be saved because access was denied.",
                32 or 33 => "The file could not be saved because it is in use.",
                39 or 112 => "The file could not be saved because the disk is full.",
                206 => "The file could not be saved because the path is too long.",
                _ when exception is UnauthorizedAccessException => "The file could not be saved because access was denied.",
                _ => "The file could not be saved."
            };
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
