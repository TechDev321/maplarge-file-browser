namespace TestProject.FileBrowser {
    /// <summary>
    /// The caller asked for a path the server home directory does not allow.
    /// The message is safe to return to a client: it does not include server paths.
    /// </summary>
    public sealed class HomePathException : Exception {
        public HomePathException(string message) : base(message) {
        }
    }
}
