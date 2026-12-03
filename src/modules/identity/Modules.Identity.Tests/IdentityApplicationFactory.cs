using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Application;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Identity.Data;

namespace Starlights.Modules.Identity.Tests;

internal sealed class IdentityApplicationFactory(string databasePath, TestClock clock) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Integration");
        builder.ConfigureTestServices(services =>
        {
            // Preserve the actual, internally registered ownership interceptor when replacing the provider.
            var ownershipInterceptor = services.Single(descriptor => descriptor.ServiceType.FullName
                == "Starlights.Modules.Characters.Data.EntityFramework.CharacterOwnershipInterceptor").ServiceType;
            services.RemoveAll<DbContextOptions<CharactersContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<CharactersContext>>();
            services.AddDbContextFactory<CharactersContext>((provider, options) => options
                .UseSqlite($"Data Source={Path.Combine(Path.GetDirectoryName(databasePath)!, "characters.db")};Pooling=False")
                .AddInterceptors((IInterceptor)provider.GetRequiredService(ownershipInterceptor)));
            services.RemoveAll<DbContextOptions<IdentityContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
            services.AddDbContext<IdentityContext>(options => options.UseSqlite($"Data Source={databasePath};Pooling=False"));
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        });
    }

    public async Task InitializeAsync()
    {
        await using var identity = new IdentityContext(new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False").Options);
        await identity.Database.EnsureCreatedAsync();
        await using var characters = new CharactersContext(new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(Path.GetDirectoryName(databasePath)!, "characters.db")};Pooling=False").Options);
        await characters.Database.EnsureCreatedAsync();
    }

    public HttpClient CreateBrowser()
    {
        return CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    }
}
