using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using TestProject.FileBrowser;

namespace TestProject.Controllers {
    [ApiController]
    [Route("api")]
    public sealed class FilesController : ControllerBase {
        private readonly DirectoryBrowser _browser;
        private readonly FileStore _files;
        private readonly EntryCommands _commands;

        public FilesController(DirectoryBrowser browser, FileStore files, EntryCommands commands) {
            _browser = browser;
            _files = files;
            _commands = commands;
        }

        [HttpGet("browse")]
        public Listing Browse([FromQuery] string? path) {
            return WithUploadLimit(_browser.Browse(path));
        }

        [HttpGet("search")]
        public Listing Search([FromQuery] string? path, [FromQuery] string? query) {
            return WithUploadLimit(_browser.Search(path, query));
        }

        [HttpGet("download")]
        public IActionResult Download([FromQuery] string? path) {
            var file = _files.Open(path);
            return PhysicalFile(file.FullPath, "application/octet-stream", file.Name, enableRangeProcessing: true);
        }

        [HttpPost("upload")]
        public async Task<Entry> Upload([FromQuery] string? path, IFormFile? file, CancellationToken cancellationToken) {
            if (file is null) {
                throw new FileRequestException("Choose a file to upload.");
            }

            await using var content = file.OpenReadStream();
            return await _files.SaveAsync(path, file.FileName, content, cancellationToken);
        }

        [HttpPost("delete")]
        public IActionResult Delete([FromQuery] string? path) {
            _commands.Delete(path);
            return NoContent();
        }

        [HttpPost("move")]
        public Entry Move([FromQuery] string? path, [FromQuery] string? destination) {
            return _commands.Move(path, destination);
        }

        [HttpPost("copy")]
        public Entry Copy([FromQuery] string? path, [FromQuery] string? destination) {
            return _commands.Copy(path, destination);
        }

        private Listing WithUploadLimit(Listing listing) {
            listing.MaxUploadBytes = HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>()?.MaxRequestBodySize;
            return listing;
        }
    }
}
