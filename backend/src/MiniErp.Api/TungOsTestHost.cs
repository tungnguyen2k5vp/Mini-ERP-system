using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Infrastructure.Auth;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Api;

// Explicit synthetic-only host; never changes the ordinary application startup.
internal sealed record TungOsTestHost(string Database, string Root, bool Initialize)
{
    internal static TungOsTestHost? Configure(WebApplicationBuilder builder, string[] args, string connection)
    {
        if (Environment.GetEnvironmentVariable("TUNGOS_TEST_MODE") != "1")
        {
            if (args.Contains("--tungos-initialize")) throw new InvalidOperationException("TUNGOS_TEST_MODE required.");
            return null;
        }
        if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("TungOS test host requires Windows DPAPI.");
        if (!Uri.TryCreate(builder.Configuration["urls"], UriKind.Absolute, out var url) ||
            url.Scheme != "http" || url.Host != "127.0.0.1" || url.Port < 1024 ||
            url.AbsolutePath != "/" || url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0)
            throw new InvalidOperationException("Explicit single loopback test URL required.");
        var sql = new SqlConnectionStringBuilder(connection);
        if (!Regex.IsMatch(sql.InitialCatalog, "^MiniErp_Test_TungOS_[a-f0-9]{32}$") ||
            sql.DataSource != "lpc:localhost" || !sql.IntegratedSecurity ||
            args.Any(a => a is "--migrate" or "--seed" or "--provision-admin"))
            throw new InvalidOperationException("TungOS requires isolated local synthetic SQL and forbids ordinary provisioning commands.");
        var root = Path.GetFullPath(Environment.GetEnvironmentVariable("TUNGOS_TEST_ROOT")
            ?? throw new InvalidOperationException("TUNGOS_TEST_ROOT required."));
        for (var current = new DirectoryInfo(root); current is not null; current = current.Parent)
            if (!current.Exists || current.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Test runtime must exist without reparse ancestors.");
        var keys = Path.Combine(root, "keys");
        var marker = Path.Combine(root, "database-owner.txt");
        var initialize = args.Contains("--tungos-initialize");
        if (initialize ? Directory.EnumerateFileSystemEntries(root).Any() :
            !File.Exists(marker) || File.GetAttributes(marker).HasFlag(FileAttributes.ReparsePoint) ||
            File.ReadAllText(marker) != sql.InitialCatalog)
            throw new InvalidOperationException("Fresh initialization root or matching initialized ownership marker required.");
        if (!initialize && (!Directory.Exists(keys) || File.GetAttributes(keys).HasFlag(FileAttributes.ReparsePoint)))
            throw new InvalidOperationException("Isolated key directory required.");
        builder.Services.AddDataProtection().SetApplicationName(sql.InitialCatalog)
            .PersistKeysToFileSystem(new DirectoryInfo(keys)).ProtectKeysWithDpapi();
        builder.Configuration["Assistant:Enabled"] = "false";
        return new(sql.InitialCatalog, root, initialize);
    }

    internal async Task InitializeAsync(WebApplication app, string connection)
    {
        var master = new SqlConnectionStringBuilder(connection) { InitialCatalog = "master" };
        await using var sql = new SqlConnection(master.ConnectionString);
        await sql.OpenAsync();
        await using var command = sql.CreateCommand();
        command.CommandText = "SELECT DB_ID(@name)";
        command.Parameters.AddWithValue("@name", Database);
        if (await command.ExecuteScalarAsync() is not DBNull)
            throw new InvalidOperationException("Existing database initialization refused; no migrations or seeds applied.");
        command.Parameters.Clear();
        command.CommandText = $"CREATE DATABASE [{Database}]";
        await command.ExecuteNonQueryAsync();
        Directory.CreateDirectory(Path.Combine(Root, "keys"));
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.MigrateAsync();
        var provisioner = scope.ServiceProvider.GetRequiredService<IdentityProvisioner>();
        await provisioner.EnsureRolesAsync(CancellationToken.None);
        await provisioner.EnsureAdministratorAsync(
            app.Configuration["Seed:AdminEmail"] ?? throw new InvalidOperationException("Synthetic Seed__AdminEmail required."),
            app.Configuration["Seed:AdminPassword"] ?? throw new InvalidOperationException("Synthetic Seed__AdminPassword required."),
            CancellationToken.None);
        await File.WriteAllTextAsync(Path.Combine(Root, "database-owner.txt"), Database);
    }
}
