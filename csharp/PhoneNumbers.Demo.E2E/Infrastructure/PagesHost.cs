using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace PhoneNumbers.Demo.E2E.Infrastructure;

/// <summary>
/// A loopback static file server that behaves like GitHub Pages for a project site: files are
/// served under <c>/&lt;repository&gt;/</c> only, a folder serves its <c>index.html</c>,
/// <c>/x</c> serves <c>x.html</c> when there is one (no redirect), and any other path
/// is answered with status 404 and the body of the site's <c>404.html</c>. No extra headers, no SPA
/// rewrite: if the published site depends on anything Pages doesn't do, it fails here too.
/// </summary>
internal sealed class PagesHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private PagesHost(WebApplication app, Uri origin)
    {
        _app = app;
        Origin = origin;
    }

    public Uri Origin { get; }

    public static async Task<PagesHost> StartAsync(string root, string pathBase)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));

        var app = builder.Build();
        var files = new PhysicalFileProvider(root);
        var notFoundPage = Path.Combine(root, "404.html");

        app.Map(pathBase.TrimEnd('/'), site =>
        {
            site.Use((context, next) =>
            {
                var path = context.Request.Path.Value;
                if (!files.GetFileInfo(path!).Exists && files.GetFileInfo(path + ".html").Exists)
                    context.Request.Path = path + ".html";
                return next(context);
            });
            site.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            site.UseStaticFiles(new StaticFileOptions { FileProvider = files, ServeUnknownFileTypes = true });
            site.Run(context => NotFound(context, notFoundPage));
        });
        app.Run(context => NotFound(context, page: null));

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new PagesHost(app, new Uri(address));
    }

    private static async Task NotFound(HttpContext context, string? page)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        if (page is not null && File.Exists(page))
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(page);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
