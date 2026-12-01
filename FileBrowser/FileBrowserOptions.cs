namespace TestProject.FileBrowser {
    public sealed class FileBrowserOptions {
        public const string SectionName = "FileBrowser";

        /// <summary>
        /// The only directory the API may read or write.
        /// Absolute, or relative to the application content root.
        /// </summary>
        public string HomeDirectory { get; set; } = "";
    }
}
