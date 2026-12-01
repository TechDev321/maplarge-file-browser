namespace TestProject.FileBrowser {
    static class FileEntries {
        public static Entry Describe(ServerHome home, string fullPath) {
            var attributes = File.GetAttributes(fullPath);
            var link = (attributes & FileAttributes.ReparsePoint) != 0;
            var directory = (attributes & FileAttributes.Directory) != 0;
            long? size = null;
            DateTime? modified = null;
            if (!link) {
                modified = File.GetLastWriteTimeUtc(fullPath);
                if (!directory) {
                    size = new FileInfo(fullPath).Length;
                }
            }

            return new Entry {
                Name = Path.GetFileName(fullPath),
                Path = home.ToRelative(fullPath),
                Type = directory ? Entry.Folder : Entry.File,
                Size = size,
                Modified = modified
            };
        }
    }
}
