using Microsoft.AspNetCore.Mvc;
using TestProject.FileBrowser;

namespace TestProject.Controllers {
    [ApiController]
    [Route("api")]
    public sealed class FilesController : ControllerBase {
        private readonly DirectoryBrowser _browser;
        private readonly FileStore _files;

        public FilesController(DirectoryBrowser browser, FileStore files) {
            _browser = browser;
            _files = files;
        }

        [HttpGet("browse")]
        public Listing Browse([FromQuery] string? path) {
            return _browser.Browse(path);
        }

        [HttpGet("search")]
        public Listing Search([FromQuery] string? path, [FromQuery] string? query) {
            return _browser.Search(path, query);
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
    }
}
