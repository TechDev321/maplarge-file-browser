using System.Text.Json.Serialization;

namespace TestProject.FileBrowser {
    public sealed class Entry {
        public const string File = "file";
        public const string Folder = "folder";

        public string Name { get; init; } = "";
        public string Path { get; init; } = "";
        public string Type { get; init; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? Size { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? Modified { get; init; }
    }

    public sealed class Listing {
        public string Path { get; init; } = "";

        /// <summary>
        /// Relative path of the parent folder. Null at the home directory.
        /// An empty string is the home directory.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Parent { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Query { get; init; }

        public int FolderCount { get; init; }
        public int FileCount { get; init; }
        public long TotalSize { get; init; }
        public bool Truncated { get; init; }
        public IReadOnlyList<Entry> Entries { get; init; } = [];

        /// <summary>
        /// Largest request body the server will accept, in bytes.
        /// The page uses this to explain an upload that the browser cannot finish.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? MaxUploadBytes { get; set; }
    }
}
