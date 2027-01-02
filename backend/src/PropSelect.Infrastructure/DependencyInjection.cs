using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Application.Brokers;
using PropSelect.Application.Common;
using PropSelect.Application.Crm;
using PropSelect.Application.Imports;
using PropSelect.Application.Inquiries;
using PropSelect.Application.Masterplans;
using PropSelect.Application.Projects;
using PropSelect.Application.Team;
using PropSelect.Infrastructure.Crm;
using PropSelect.Infrastructure.Drawings;
using PropSelect.Infrastructure.Identity;
using PropSelect.Infrastructure.Mail;
using PropSelect.Infrastructure.Operations;
using PropSelect.Infrastructure.Persistence;
using PropSelect.Infrastructure.Spreadsheets;

namespace PropSelect.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString, IConfiguration configuration)
    {
        services.AddDbContext<PropSelectDbContext>(o => o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
        services.AddScoped<IAppDb>(s => s.GetRequiredService<PropSelectDbContext>());
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(s => s.GetRequiredService<TenantContext>());
        services.AddScoped<IPublicProjectQueries, PublicProjectQueries>();
        services.AddScoped<IInquiryStore, InquiryStore>();
        services.AddScoped<IInquiryAlerts, InquiryAlerts>();
        services.AddScoped<IReservationMail, ReservationMail>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<AccountService>();
        services.AddSingleton<ISpreadsheets, ExcelSpreadsheets>();
        services.AddSingleton<IPlanDrawings, PlanDrawings>();

        // A fixed name, so a copy of the app in another folder can still read keys saved by this one.
        var protection = services.AddDataProtection().SetApplicationName("PropSelect");
        // These keys protect sign-in cookies, email links and Odoo keys. They must outlive the container and be backed up.
        if (configuration["DataProtection:Path"] is { Length: > 0 } path) protection.PersistKeysToFileSystem(new DirectoryInfo(path));
        services.AddSingleton<ISecretStore, SecretStore>();
        services.AddSingleton<OdooCrm>();
        services.AddSingleton<ICrm>(s => s.GetRequiredService<OdooCrm>());
        services.AddSingleton<IUnitRecords>(s => s.GetRequiredService<OdooCrm>());
        services.AddSingleton<IOnlineSheets, OnlineSheets>();
        services.AddHostedService<CrmSender>();

        services.AddMemoryCache();
        services.AddSingleton<IWebAddresses, WebAddresses>();
        services.AddScoped<PreviewPass>();
        services.AddSingleton<Mailer>();
        services.AddSingleton<IMailer>(s => s.GetRequiredService<Mailer>());
        services.AddHostedService(s => s.GetRequiredService<Mailer>());
        services.AddSingleton<AccountMail>();
        services.AddSingleton<TeamMail>();
        services.AddSingleton<IInvitationMail>(s => s.GetRequiredService<AccountMail>());

        services.AddSingleton<SenderPulse>();
        services.AddSingleton<Cleaner>();
        services.AddHostedService(s => s.GetRequiredService<Cleaner>());
        services.AddSingleton<Reminders>();
        services.AddHostedService(s => s.GetRequiredService<Reminders>());
        services.AddScoped<SourceKeys>();
        services.AddSingleton<UnitSchedule>();
        services.AddHostedService(s => s.GetRequiredService<UnitSchedule>());
        services.AddHealthChecks().AddCheck<DatabaseCheck>("database").AddCheck<SenderCheck>("odooSender").AddCheck<BackupCheck>("backup");

        services.AddIdentityCore<AppUser>(o =>
        {
            // Length matters more than character rules.
            o.Password.RequiredLength = AccountService.MinimumPasswordLength;
            o.Password.RequireDigit = o.Password.RequireLowercase = o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = false;
            o.User.RequireUniqueEmail = true;
            o.User.AllowedUserNameCharacters = null!; // The email is the user name and is validated separately.
            o.Lockout.MaxFailedAccessAttempts = 5;
            o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        }).AddEntityFrameworkStores<PropSelectDbContext>().AddSignInManager().AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));
        // A new password signs out every other device within a minute.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
        return services;
    }
}
