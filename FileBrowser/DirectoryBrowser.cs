namespace TestProject.FileBrowser {
    /// <summary>
    /// Lists one folder, or searches under it, without loading a whole tree.
    /// Browse reads a single directory. Search walks one directory at a time,
    /// stops at a match limit, and does not follow links.
    /// </summary>
    public sealed class DirectoryBrowser {
        public const int DefaultBrowseLimit = 2000;
        public const int DefaultSearchLimit = 200;

        private readonly ServerHome _home;
        private readonly int _browseLimit;
        private readonly int _searchLimit;

        public DirectoryBrowser(ServerHome home, int browseLimit = DefaultBrowseLimit, int searchLimit = DefaultSearchLimit) {
            _home = home;
            _browseLimit = browseLimit;
            _searchLimit = searchLimit;
        }

        public Listing Browse(string? relativePath) {
            var full = RequireFolder(relativePath);
            var entries = new List<Entry>();
            foreach (var child in ReadEntries(full)) {
                var entry = TryDescribe(child);
                if (entry is not null) {
                    entries.Add(entry);
                }
            }

            Sort(entries);
            // Counts describe the whole folder. The entry list is capped so one huge directory
            // does not become a huge JSON response.
            var truncated = entries.Count > _browseLimit;
            var shown = truncated ? entries.GetRange(0, _browseLimit) : entries;
            return ToListing(full, entries, shown, truncated, query: null);
        }

        public Listing Search(string? relativePath, string? query) {
            var full = RequireFolder(relativePath);
            var term = query?.Trim() ?? "";
            if (term.Length == 0) {
                return ToListing(full, [], [], truncated: false, term);
            }

            var matches = new List<Entry>();
            var pending = new Queue<string>();
            pending.Enqueue(full);
            var truncated = false;

            while (pending.Count > 0 && !truncated) {
                var directory = pending.Dequeue();
                foreach (var child in ReadEntries(directory)) {
                    if (matches.Count >= _searchLimit) {
                        truncated = true;
                        break;
                    }

                    FileAttributes attributes;
                    try {
                        attributes = File.GetAttributes(child);
                    } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or IOException) {
                        continue;
                    }

                    var link = (attributes & FileAttributes.ReparsePoint) != 0;
                    var directoryChild = (attributes & FileAttributes.Directory) != 0;
                    var name = Path.GetFileName(child);
                    if (name.Contains(term, StringComparison.OrdinalIgnoreCase)) {
                        var entry = TryDescribe(child);
                        if (entry is not null) {
                            matches.Add(entry);
                        }
                    }

                    // A link is listed by its own name, then left alone.
                    // Following it could walk out of the home directory or loop.
                    if (!directoryChild || link) {
                        continue;
                    }

                    if (matches.Count >= _searchLimit) {
                        truncated = true;
                        break;
                    }

                    pending.Enqueue(child);
                }
            }

            Sort(matches);
            return ToListing(full, matches, matches, truncated, term);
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

        private Entry? TryDescribe(string fullPath) {
            try {
                return FileEntries.Describe(_home, fullPath);
            } catch (Exception ex) when (ex is HomePathException or FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or IOException) {
                return null;
            }
        }

        private Listing ToListing(string full, IReadOnlyList<Entry> counted, IReadOnlyList<Entry> shown, bool truncated, string? query) {
            var relative = _home.ToRelative(full);
            string? parent = null;
            if (relative.Length > 0) {
                var parentFull = Path.GetDirectoryName(full);
                parent = parentFull is null ? "" : _home.ToRelative(parentFull);
            }

            return new Listing {
                Path = relative,
                Parent = parent,
                Query = query,
                FolderCount = counted.Count(entry => entry.Type == Entry.Folder),
                FileCount = counted.Count(entry => entry.Type == Entry.File),
                TotalSize = counted.Sum(entry => entry.Size ?? 0),
                Truncated = truncated,
                Entries = shown
            };
        }

        private static void Sort(List<Entry> entries) {
            entries.Sort((left, right) => {
                var type = Rank(left.Type).CompareTo(Rank(right.Type));
                if (type != 0) {
                    return type;
                }

                return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static int Rank(string type) {
            return type == Entry.Folder ? 0 : 1;
        }

        private static IEnumerable<string> ReadEntries(string directory) {
            using var enumerator = Directory.EnumerateFileSystemEntries(directory).GetEnumerator();
            while (true) {
                bool more;
                try {
                    more = enumerator.MoveNext();
                } catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or IOException) {
                    yield break;
                }

                if (!more) {
                    yield break;
                }

                yield return enumerator.Current;
            }
        }
    }
}
