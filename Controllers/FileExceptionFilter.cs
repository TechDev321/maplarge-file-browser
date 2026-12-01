using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TestProject.FileBrowser;

namespace TestProject.Controllers {
    public sealed class FileExceptionFilter : IExceptionFilter {
        public void OnException(ExceptionContext context) {
            var (status, message) = context.Exception switch {
                HomePathException ex => (StatusCodes.Status400BadRequest, ex.Message),
                FileRequestException ex => (StatusCodes.Status400BadRequest, ex.Message),
                DirectoryNotFoundException => (StatusCodes.Status404NotFound, "The folder was not found."),
                FileNotFoundException => (StatusCodes.Status404NotFound, "The file was not found."),
                UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "The folder is not accessible."),
                IOException => (StatusCodes.Status500InternalServerError, "The file could not be read or written."),
                _ => (0, null)
            };

            if (message is null) {
                return;
            }

            context.Result = new ObjectResult(new { error = message }) { StatusCode = status };
            context.ExceptionHandled = true;
        }
    }
}
