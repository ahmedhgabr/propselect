using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PropSelect.Application.Common;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Operations;

public static class Production
{
    /// <summary>Refuses to start with settings that are only safe on a developer's machine.</summary>
    public static void Demand(IConfiguration c)
    {
        List<string> problems = [];
        void Need(bool ok, string problem) { if (!ok) problems.Add(problem); }
        Need(Uri.TryCreate(c["App:PublicUrl"], UriKind.Absolute, out var url) && url.Scheme == "https", "App:PublicUrl must be the site's https address.");
        Need(c["DataProtection:Path"] is { Length: > 0 }, "DataProtection:Path must be a folder that is kept and backed up. Without it, every Odoo key is lost on restart.");
        Need(c["Email:Host"] is { Length: > 0 } && c["Email:From"] is { Length: > 0 }, "Email:Host and Email:From are needed for password resets.");
        Need(c["Email:Security"] is null or "" or "StartTls" or "Ssl", "Email:Security must be StartTls or Ssl.");
        Need(!c.GetValue("Crm:AllowPrivateAddresses", false), "Crm:AllowPrivateAddresses must be off, or customers could reach this server's own network.");
        Need(c["Accounts:RegistrationCode"] is { Length: >= 12 } || c.GetValue("Accounts:OpenRegistration", false),
            "Accounts:RegistrationCode must have 12 or more characters. To let anyone create a workspace, set Accounts:OpenRegistration to true.");
        Need(!string.Equals(new SqlConnectionStringBuilder(c.GetConnectionString("PropSelect")).UserID, "sa", StringComparison.OrdinalIgnoreCase),
            "The app must not use the database administrator account. Run the migrate command, which creates a limited one.");
        if (problems.Count > 0) throw new InvalidOperationException("Not safe to start:\n- " + string.Join("\n- ", problems));
    }

    /// <summary>Updates the database and gives the app's own login the right to read and write data, but nothing more.</summary>
    public static async Task MigrateAsync(IConfiguration c)
    {
        var admin = c.GetConnectionString("Admin") ?? throw new InvalidOperationException("Set ConnectionStrings__Admin to an administrator's connection string.");
        var app = new SqlConnectionStringBuilder(c.GetConnectionString("PropSelect"));
        await using var db = new PropSelectDbContext(
            new DbContextOptionsBuilder<PropSelectDbContext>().UseSqlServer(admin, sql => sql.EnableRetryOnFailure()).Options, new TenantContext());
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        await db.Database.MigrateAsync();
        // Full backups every few hours need no transaction log, which would otherwise grow until the disk is full.
        await db.Database.ExecuteSqlRawAsync("ALTER DATABASE CURRENT SET RECOVERY SIMPLE");
        // Login names and passwords cannot be parameters of these statements, so they are quoted by SQL Server itself.
        await db.Database.ExecuteSqlRawAsync("""
            DECLARE @login sysname = QUOTENAME({0}), @password nvarchar(300) = REPLACE({1}, '''', '''''');
            DECLARE @sql nvarchar(max) = IIF(SUSER_ID({0}) IS NULL, 'CREATE', 'ALTER') + ' LOGIN ' + @login + ' WITH PASSWORD = N''' + @password + '''';
            EXEC (@sql);
            -- After restoring on another server the user exists but belongs to no login.
            SET @sql = IIF(USER_ID({0}) IS NULL, 'CREATE USER ' + @login + ' FOR LOGIN ', 'ALTER USER ' + @login + ' WITH LOGIN = ') + @login;
            EXEC (@sql);
            SET @sql = 'ALTER ROLE db_datareader ADD MEMBER ' + @login + '; ALTER ROLE db_datawriter ADD MEMBER ' + @login;
            EXEC (@sql);
            """, app.UserID, app.Password);
    }
}
