using Microsoft.Extensions.Options;
using TestProject.FileBrowser;

namespace TestProject {
    public class Program {
        public static void Main(string[] args) {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.

            builder.Services.AddControllers();
            builder.Services.Configure<FileBrowserOptions>(
                builder.Configuration.GetSection(FileBrowserOptions.SectionName));
            builder.Services.AddSingleton(sp => {
                var homeDirectory = sp.GetRequiredService<IOptions<FileBrowserOptions>>().Value.HomeDirectory;
                var contentRoot = sp.GetRequiredService<IHostEnvironment>().ContentRootPath;
                return ServerHome.Create(homeDirectory, contentRoot);
            });

            var app = builder.Build();

            // Fail at startup if the home directory is missing or not a directory.
            var home = app.Services.GetRequiredService<ServerHome>();
            app.Logger.LogInformation("Server home directory: {HomeDirectory}", home.RootPath);

            // Configure the HTTP request pipeline.

            app.UseHttpsRedirection();

            app.UseStaticFiles();

            app.MapControllers();

            app.Run();
        }
    }
}