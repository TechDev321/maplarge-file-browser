using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TestProject.FileBrowser;
using Xunit;

namespace TestProject.Tests {
    public sealed class FilesApiTests : IClassFixture<FilesApiFactory> {
        private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

        private readonly FilesApiFactory _factory;

        public FilesApiTests(FilesApiFactory factory) {
            _factory = factory;
        }

        [Fact]
        public async Task Browse_search_upload_and_download_use_json_and_stay_inside_the_home_directory() {
            var folder = Guid.NewGuid().ToString("n");
            Directory.CreateDirectory(Path.Combine(_factory.Home, folder));
            File.WriteAllText(Path.Combine(_factory.Home, folder, "seed.txt"), "ab");
            using var client = _factory.CreateClient();

            var listed = await client.GetFromJsonAsync<ListingBody>("/api/browse?path=" + folder, Json);
            Assert.NotNull(listed);
            Assert.Equal(folder, listed.Path);
            Assert.Equal(1, listed.FileCount);
            Assert.Equal(0, listed.FolderCount);
            Assert.Equal(2, listed.TotalSize);
            Assert.Equal("seed.txt", listed.Entries[0].Name);
            Assert.Equal("file", listed.Entries[0].Type);

            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(Encoding.UTF8.GetBytes("hello"));
            file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            form.Add(file, "file", "note.txt");
            var uploaded = await client.PostAsync("/api/upload?path=" + folder, form);
            uploaded.EnsureSuccessStatusCode();
            var saved = await uploaded.Content.ReadFromJsonAsync<EntryBody>(Json);
            Assert.NotNull(saved);
            Assert.Equal(folder + "/note.txt", saved.Path);
            Assert.Equal(5, saved.Size);

            var download = await client.GetAsync("/api/download?path=" + Uri.EscapeDataString(folder + "/note.txt"));
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal("hello", await download.Content.ReadAsStringAsync());
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Contains("note.txt", download.Content.Headers.ContentDisposition?.FileName);

            var outside = await client.GetAsync("/api/download?path=" + Uri.EscapeDataString("../secret.txt"));
            Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
            Assert.DoesNotContain(_factory.Home, await outside.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

            var found = await client.GetFromJsonAsync<ListingBody>(
                "/api/search?path=" + folder + "&query=note", Json);
            Assert.NotNull(found);
            Assert.Equal(1, found.FileCount);
            Assert.Equal("note.txt", found.Entries[0].Name);

            var escaped = await client.GetAsync("/api/browse?path=" + Uri.EscapeDataString("../outside"));
            var error = await escaped.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, escaped.StatusCode);
            Assert.Contains("home directory", error);
            Assert.DoesNotContain(_factory.Home, error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Delete_move_and_copy_use_json_and_stay_inside_the_home_directory() {
            var folder = Guid.NewGuid().ToString("n");
            Directory.CreateDirectory(Path.Combine(_factory.Home, folder, "docs"));
            File.WriteAllText(Path.Combine(_factory.Home, folder, "docs", "note.txt"), "hello");
            using var client = _factory.CreateClient();

            var copied = await client.PostAsync(
                "/api/copy?path=" + Uri.EscapeDataString(folder + "/docs/note.txt") + "&destination=" + folder,
                null);
            copied.EnsureSuccessStatusCode();
            var copyBody = await copied.Content.ReadFromJsonAsync<EntryBody>(Json);
            Assert.NotNull(copyBody);
            Assert.Equal(folder + "/note.txt", copyBody.Path);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(_factory.Home, folder, "docs", "note.txt")));

            var moved = await client.PostAsync(
                "/api/move?path=" + Uri.EscapeDataString(folder + "/docs") + "&destination=" + Uri.EscapeDataString(folder + "/hold"),
                null);
            Assert.Equal(HttpStatusCode.NotFound, moved.StatusCode);

            Directory.CreateDirectory(Path.Combine(_factory.Home, folder, "hold"));
            moved = await client.PostAsync(
                "/api/move?path=" + Uri.EscapeDataString(folder + "/docs") + "&destination=" + Uri.EscapeDataString(folder + "/hold"),
                null);
            moved.EnsureSuccessStatusCode();
            var moveBody = await moved.Content.ReadFromJsonAsync<EntryBody>(Json);
            Assert.NotNull(moveBody);
            Assert.Equal(folder + "/hold/docs", moveBody.Path);
            Assert.Equal("folder", moveBody.Type);

            var deleted = await client.PostAsync(
                "/api/delete?path=" + Uri.EscapeDataString(folder + "/hold/docs"),
                null);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.False(Directory.Exists(Path.Combine(_factory.Home, folder, "hold", "docs")));
            Assert.True(File.Exists(Path.Combine(_factory.Home, folder, "note.txt")));

            var outside = await client.PostAsync(
                "/api/delete?path=" + Uri.EscapeDataString("../secret.txt"),
                null);
            var error = await outside.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
            Assert.DoesNotContain(_factory.Home, error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Upload_over_the_limit_returns_that_reason() {
            using var client = _factory.WithWebHostBuilder(builder => {
                builder.ConfigureServices(services => {
                    services.Configure<FormOptions>(options => {
                        options.MultipartBodyLengthLimit = 32;
                    });
                });
            }).CreateClient();

            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(new byte[200]), "file", "big.bin");
            var response = await client.PostAsync("/api/upload", form);
            var body = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
            Assert.Contains("The file is larger than the upload limit of 32 bytes.", body);
            Assert.DoesNotContain("traceId", body);
            Assert.DoesNotContain(_factory.Home, body, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Upload_onto_a_read_only_file_says_access_was_denied() {
            var name = Guid.NewGuid().ToString("n") + ".txt";
            var full = Path.Combine(_factory.Home, name);
            File.WriteAllText(full, "x");
            File.SetAttributes(full, FileAttributes.ReadOnly);
            try {
                using var client = _factory.CreateClient();
                using var form = new MultipartFormDataContent();
                form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("new")), "file", name);
                var response = await client.PostAsync("/api/upload", form);
                var body = await response.Content.ReadAsStringAsync();

                Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
                Assert.Contains("The file could not be saved because access was denied.", body);
                Assert.DoesNotContain(_factory.Home, body, StringComparison.OrdinalIgnoreCase);
            } finally {
                File.SetAttributes(full, FileAttributes.Normal);
            }
        }
    }

    public sealed class UploadErrorsTests {
        [Fact]
        public void Request_body_too_large_uses_the_request_limit() {
            var described = UploadErrors.Describe(
                "Failed to read the request form. Request body too large.",
                30_000_000);

            Assert.Equal("The file is larger than the upload limit of 30,000,000 bytes.", described);
        }
    }

    public sealed class FilesApiFactory : WebApplicationFactory<Program> {
        public string Home { get; } = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "files-api-" + Guid.NewGuid().ToString("n"))).FullName;

        protected override void ConfigureWebHost(IWebHostBuilder builder) {
            builder.ConfigureAppConfiguration(config => {
                config.AddInMemoryCollection(new Dictionary<string, string?> {
                    ["FileBrowser:HomeDirectory"] = Home
                });
            });
        }

        protected override void Dispose(bool disposing) {
            base.Dispose(disposing);
            if (disposing) {
                TestLinks.Delete(Home);
            }
        }
    }

    sealed class ListingBody {
        public string Path { get; set; } = "";
        public int FolderCount { get; set; }
        public int FileCount { get; set; }
        public long TotalSize { get; set; }
        public List<EntryBody> Entries { get; set; } = [];
    }

    sealed class EntryBody {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public string Type { get; set; } = "";
        public long? Size { get; set; }
    }
}
