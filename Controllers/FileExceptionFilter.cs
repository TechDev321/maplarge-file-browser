using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TestProject.FileBrowser;

namespace TestProject.Controllers {
    public sealed class FileExceptionFilter : IExceptionFilter {
        public void OnException(ExceptionContext context) {
            var (status, message) = Describe(context.Exception, RequestLimit(context.HttpContext));
            if (message is null) {
                return;
            }

            context.Result = new ObjectResult(new { error = message }) { StatusCode = status };
            context.ExceptionHandled = true;
        }

        public static IActionResult InvalidModelState(ActionContext context) {
            var message = context.ModelState
                .SelectMany(entry => entry.Value?.Errors ?? [])
                .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? error.Exception?.Message : error.ErrorMessage)
                .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text))
                ?? "The request could not be read.";

            if (UploadErrors.TryDescribe(message, RequestLimit(context.HttpContext), out var described)) {
                return new ObjectResult(new { error = described }) {
                    StatusCode = StatusCodes.Status413PayloadTooLarge
                };
            }

            return new BadRequestObjectResult(new { error = message });
        }

        private static (int Status, string? Message) Describe(Exception exception, long? requestLimit) {
            return exception switch {
                HomePathException ex => (StatusCodes.Status400BadRequest, ex.Message),
                FileRequestException ex => (StatusCodes.Status400BadRequest, ex.Message),
                BadHttpRequestException ex when ex.StatusCode == StatusCodes.Status413PayloadTooLarge
                    => (StatusCodes.Status413PayloadTooLarge, UploadErrors.Describe(ex.Message, requestLimit)),
                InvalidDataException ex when UploadErrors.TryDescribe(ex.Message, requestLimit, out var described)
                    => (StatusCodes.Status413PayloadTooLarge, described),
                DirectoryNotFoundException => (StatusCodes.Status404NotFound, "The folder was not found."),
                FileNotFoundException => (StatusCodes.Status404NotFound, "The file was not found."),
                UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "The folder is not accessible."),
                IOException ex when ex.Message.StartsWith("The file could not be saved", StringComparison.Ordinal)
                    => (StatusCodes.Status500InternalServerError, ex.Message),
                IOException => (StatusCodes.Status500InternalServerError, "The file could not be read or written."),
                _ => (0, null)
            };
        }

        private static long? RequestLimit(HttpContext httpContext) {
            return httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>()?.MaxRequestBodySize;
        }
    }
}
