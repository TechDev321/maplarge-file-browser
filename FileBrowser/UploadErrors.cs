using System.Globalization;

namespace TestProject.FileBrowser {
    /// <summary>
    /// Client-safe text for an upload the server refused because of its size.
    /// Framework messages name the limit, but they are not what the page should show.
    /// </summary>
    public static class UploadErrors {
        public static string Describe(string? message, long? requestLimit) {
            return TryDescribe(message, requestLimit, out var described)
                ? described
                : Format(requestLimit);
        }

        public static bool TryDescribe(string? message, long? requestLimit, out string description) {
            description = "";
            if (string.IsNullOrWhiteSpace(message)) {
                return false;
            }

            if (TryReadLimit(message, "Multipart body length limit ", out var multipart)
                || TryReadLimit(message, "max request body size is ", out multipart)) {
                description = Format(multipart);
                return true;
            }

            if (message.Contains("Request body too large", StringComparison.OrdinalIgnoreCase)) {
                description = Format(requestLimit);
                return true;
            }

            return false;
        }

        public static string Format(long? bytes) {
            if (bytes is null or <= 0) {
                return "The file is larger than the upload limit.";
            }

            return "The file is larger than the upload limit of "
                + bytes.Value.ToString("N0", CultureInfo.InvariantCulture)
                + " bytes.";
        }

        private static bool TryReadLimit(string message, string marker, out long limit) {
            limit = 0;
            var index = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0) {
                return false;
            }

            var start = index + marker.Length;
            var end = start;
            while (end < message.Length && char.IsDigit(message[end])) {
                end++;
            }

            return long.TryParse(
                    message.AsSpan(start, end - start),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out limit)
                && limit > 0;
        }
    }
}
