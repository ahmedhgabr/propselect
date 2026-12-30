using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Application.Common;
using PropSelect.Application.Imports;
using PropSelect.Application.Inquiries;
using PropSelect.Application.Masterplans;
using PropSelect.Application.Projects;
using PropSelect.Infrastructure.Drawings;
using PropSelect.Infrastructure.Identity;
using PropSelect.Infrastructure.Persistence;
using PropSelect.Infrastructure.Spreadsheets;

namespace PropSelect.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PropSelectDbContext>(o => o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
        services.AddScoped<IAppDb>(s => s.GetRequiredService<PropSelectDbContext>());
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(s => s.GetRequiredService<TenantContext>());
        services.AddScoped<IPublicProjectQueries, PublicProjectQueries>();
        services.AddScoped<IInquiryStore, InquiryStore>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<AccountService>();
        services.AddSingleton<ISpreadsheets, ExcelSpreadsheets>();
        services.AddSingleton<IPlanDrawings, PlanDrawings>();

        services.AddIdentityCore<AppUser>(o =>
        {
            // Length matters more than character rules.
            o.Password.RequiredLength = AccountService.MinimumPasswordLength;
            o.Password.RequireDigit = o.Password.RequireLowercase = o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = false;
            o.User.RequireUniqueEmail = true;
            o.User.AllowedUserNameCharacters = null!; // The email is the user name and is validated separately.
            o.Lockout.MaxFailedAccessAttempts = 5;
            o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        }).AddEntityFrameworkStores<PropSelectDbContext>().AddSignInManager();
        return services;
    }
}
