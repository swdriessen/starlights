using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Email;
using Starlights.Modules.Identity.Features;
using Starlights.Modules.Identity.Security;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Identity;

/// <summary>Registers isolated account storage and standard authentication/authorization integration.</summary>
public static class IdentityModule
{
    /// <summary>Registers Identity with durable SQL Server storage and browser cookie sessions.</summary>
    public static void AddIdentityModule(this IHostApplicationBuilder builder)
    {
        if (builder.Services.Any(service => service.ServiceType == typeof(RegistrationMarker)))
        {
            throw new InvalidOperationException("The Identity module is already registered.");
        }

        builder.Services.AddSingleton(new RegistrationMarker());
        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddSource(IdentitySessions.ActivitySource.Name))
            .WithMetrics(metrics => metrics.AddMeter(EmailDeliveryService.MeterName));

        builder.Services.AddDbContext<IdentityContext>(options =>
        {
            var connectionString = builder.Configuration.GetConnectionString("starlights-db");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Identity requires the 'starlights-db' SQL Server connection string.");
            }
            options.UseSqlServer(connectionString, sql => sql
                .MigrationsHistoryTable("__EFMigrationsHistory", "identity")
                .EnableRetryOnFailure());
        });

        builder.Services.AddDataProtection().SetApplicationName("Starlights")
            .PersistKeysToDbContext<IdentityContext>();
        builder.Services.AddScoped<IUserConfirmation<ApplicationUser>, AccountConfirmation>();
        builder.Services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.SignIn.RequireConfirmedAccount = true;
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<IdentityContext>()
            .AddSignInManager<IdentitySignInManager>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName);
        builder.Services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
            options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
        }).AddIdentityCookies();
        builder.Services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "Starlights.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ITicketStore, DatabaseTicketStore>();
        builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<TimeProvider, ITicketStore>((options, time, tickets) =>
            {
                options.TimeProvider = time;
                options.SessionStore = tickets;
            });
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.Name = "Starlights.Antiforgery";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });
        builder.Services.AddHttpContextAccessor();
        builder.Services.TryAddSingleton<ICurrentUser, HttpContextCurrentUser>();
        builder.Services.AddScoped<IIdentitySessions, IdentitySessions>();
        builder.Services.AddScoped<IAccountAdministration, AccountAdministration>();
        AddAccountOptions(builder.Services);
        AddAccountEmail(builder.Services);
        AddAccountWorkflows(builder.Services);
    }

    private static void AddAccountWorkflows(IServiceCollection services)
    {
        services.AddValidation();
        services.AddScoped<IPendingRegistrations, PendingRegistrations>();
        services.AddScoped<IAccountRegistration, AccountRegistration>();
        services.AddScoped<IPasswordRecovery, PasswordRecovery>();
        services.AddScoped<IAccountChanges, AccountChanges>();
        services.AddSingleton<IAccountMessenger, AccountMessenger>();
        services.AddRateLimiter(options =>
            options.AddPolicy<string, AccountRateLimiterPolicy>(AccountRateLimiterPolicy.PolicyName));
    }

    private static void AddAccountOptions(IServiceCollection services)
    {
        services.AddOptions<RegistrationOptions>().BindConfiguration(RegistrationOptions.SectionName);
        services.AddOptions<AccountLimitOptions>().BindConfiguration(AccountLimitOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<AccountLinkOptions>, AccountLinkOptionsValidator>();
        services.AddOptions<AccountLinkOptions>().BindConfiguration(AccountLinkOptions.SectionName).ValidateOnStart();
        services.AddOptions<DataProtectionTokenProviderOptions>().Configure<IOptions<AccountLinkOptions>>(
            (options, links) => options.TokenLifespan = links.Value.ConfirmationLifetime);
        services.AddOptions<PasswordResetTokenProviderOptions>().Configure<IOptions<AccountLinkOptions>>(
            (options, links) => options.TokenLifespan = links.Value.PasswordResetLifetime);

        // Only settings that keep accounts without an email address working are configurable.
        services.AddOptions<IdentityOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            configuration.GetSection("Identity:Password").Bind(options.Password);
            configuration.GetSection("Identity:Lockout").Bind(options.Lockout);
            options.SignIn.RequireConfirmedAccount =
                configuration.GetValue("Identity:SignIn:RequireConfirmedAccount", options.SignIn.RequireConfirmedAccount);
        });
    }

    private static void AddAccountEmail(IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.SectionName)
            .Configure<IConfiguration>((options, configuration) =>
                options.MailpitConnectionString = configuration.GetConnectionString("mailpit"))
            .ValidateOnStart();
        services.AddSingleton<IEmailRecipientPolicy, EmailRecipientPolicy>();
        services.AddSingleton<IEmailQueue, EmailQueue>();
        services.AddSingleton<IAccountEmailSender>(provider =>
            provider.GetRequiredService<IOptions<EmailOptions>>().Value.Delivery == EmailDeliveryMode.None
                ? ActivatorUtilities.CreateInstance<DiscardingEmailSender>(provider)
                : ActivatorUtilities.CreateInstance<SmtpEmailSender>(provider));
        services.AddHostedService<EmailDeliveryService>();
    }

    /// <summary>Protects API requests, including retained legacy routes, with authentication and antiforgery.</summary>
    public static void UseIdentityApiProtection(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(IdentityModule).FullName + ".Protection", true))
        {
            throw new InvalidOperationException("Identity API protection is already configured.");
        }

        app.UseRateLimiter();
        app.UseMiddleware<ApiAccessMiddleware>();
    }

    /// <summary>Maps the Minimal API session, antiforgery and self-service account features.</summary>
    public static void MapIdentity(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(IdentityModule).FullName + ".Endpoints", true))
        {
            throw new InvalidOperationException("Identity endpoints are already mapped.");
        }

        app.MapIdentityEndpoints();
    }

    /// <summary>Applies only the Identity module's migrations; startup failures propagate to the caller.</summary>
    public static async Task MigrateIdentityAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IdentityContext>().Database.MigrateAsync(cancellationToken);
    }

    private sealed class RegistrationMarker;
}
