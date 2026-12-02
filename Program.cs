using Microsoft.Extensions.Options;
using TestProject.Controllers;
using TestProject.FileBrowser;

namespace TestProject {
    public class Program {
        public static void Main(string[] args) {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddControllers(options => {
                options.Filters.Add(new FileExceptionFilter());
            }).ConfigureApiBehaviorOptions(options => {
                options.InvalidModelStateResponseFactory = FileExceptionFilter.InvalidModelState;
            });
            builder.Services.Configure<FileBrowserOptions>(
                builder.Configuration.GetSection(FileBrowserOptions.SectionName));
            builder.Services.AddSingleton(sp => {
                var homeDirectory = sp.GetRequiredService<IOptions<FileBrowserOptions>>().Value.HomeDirectory;
                var contentRoot = sp.GetRequiredService<IHostEnvironment>().ContentRootPath;
                return ServerHome.Create(homeDirectory, contentRoot);
            });
            builder.Services.AddSingleton<DirectoryBrowser>();
            builder.Services.AddSingleton<FileStore>();
            builder.Services.AddSingleton<EntryCommands>();

            var app = builder.Build();

            // Fail at startup if the home directory is missing or not a directory.
            var home = app.Services.GetRequiredService<ServerHome>();
            app.Logger.LogInformation("Server home directory: {HomeDirectory}", home.RootPath);

            app.UseHttpsRedirection();

            app.UseStaticFiles();

            app.MapControllers();

            app.Run();
        }
    }
}