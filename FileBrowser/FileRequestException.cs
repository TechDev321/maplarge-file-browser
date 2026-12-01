namespace TestProject.FileBrowser {
    /// <summary>
    /// The request is well formed but asks for something this API does not do,
    /// such as browsing a file or uploading into a file.
    /// The message is safe to return to a client.
    /// </summary>
    public sealed class FileRequestException : Exception {
        public FileRequestException(string message) : base(message) {
        }
    }
}
