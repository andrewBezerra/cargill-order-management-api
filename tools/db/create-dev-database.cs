#:package Npgsql
#:property PublishAot=false

// Creates the development database on a shared PostgreSQL server, with a dedicated least-privilege login,
// and stores its connection string in the user-secrets of the API and the worker.
//
//   dotnet run tools/db/create-dev-database.cs -- [host] [--rotate]
//
// host overrides the Host of the administrator connection string (for the shared dev server: 192.168.0.115).
//
// The administrator connection string is read from the PostgresDev environment variable (process, user or
// machine scope). No credential is printed or passed on a command line.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

const string Database = "order_management";
const string Role = "order_management_app";
string[] projects = ["src/OrderManagement.Api", "src/OrderManagement.Worker"];

var rotate = args.Contains("--rotate");
var hostArgument = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal));

var adminConnectionString =
    Environment.GetEnvironmentVariable("PostgresDev", EnvironmentVariableTarget.Process)
    ?? Environment.GetEnvironmentVariable("PostgresDev", EnvironmentVariableTarget.User)
    ?? Environment.GetEnvironmentVariable("PostgresDev", EnvironmentVariableTarget.Machine)
    ?? throw new InvalidOperationException("Set the PostgresDev environment variable to an administrator connection string.");

var admin = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres", Timeout = 10 };
var host = hostArgument ?? admin.Host!;
admin.Host = host;
await using var connection = new NpgsqlConnection(admin.ConnectionString);
await connection.OpenAsync();
Console.WriteLine($"Connected to {host}:{admin.Port} as an administrator.");

string? password = null;
if (!await ExistsAsync("SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @name)", Role))
{
    password = NewPassword();
    await ExecuteAsync($"CREATE ROLE {Role} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD '{password}'");
    Console.WriteLine($"Created role {Role} (login only: no superuser, no database or role creation).");
}
else if (rotate)
{
    password = NewPassword();
    await ExecuteAsync($"ALTER ROLE {Role} PASSWORD '{password}'");
    Console.WriteLine($"Rotated the password of {Role}.");
}
else
{
    Console.WriteLine($"Role {Role} already exists; its password is kept (use --rotate to replace it).");
}

if (!await ExistsAsync("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", Database))
{
    // The application role owns the database so its migrations can create the schemas they need, and nothing more.
    await ExecuteAsync($"CREATE DATABASE {Database} OWNER {Role}");
    Console.WriteLine($"Created database {Database}, owned by {Role}.");
}
else
{
    Console.WriteLine($"Database {Database} already exists.");
}

await ExecuteAsync($"REVOKE ALL ON DATABASE {Database} FROM PUBLIC");

if (password is not null)
{
    var appConnectionString = new NpgsqlConnectionStringBuilder
    {
        Host = host,
        Port = admin.Port,
        Database = Database,
        Username = Role,
        Password = password,
    }.ConnectionString;

    foreach (var project in projects)
    {
        await StoreSecretAsync(project, "ConnectionStrings:OrderManagement", appConnectionString);
        Console.WriteLine($"Stored the connection string in the user-secrets of {project} (not printed).");
    }
}

Console.WriteLine("Done.");

async Task<bool> ExistsAsync(string sql, string name)
{
    await using var command = new NpgsqlCommand(sql, connection);
    command.Parameters.AddWithValue("name", name);
    return (bool)(await command.ExecuteScalarAsync())!;
}

async Task ExecuteAsync(string sql)
{
    await using var command = new NpgsqlCommand(sql, connection);
    await command.ExecuteNonQueryAsync();
}

// Letters and digits only, so it can be embedded in DDL (which takes no parameters) without escaping.
static string NewPassword() =>
    RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 40);

// Sends the secret through standard input as JSON, so it never appears in a process argument list.
static async Task StoreSecretAsync(string project, string key, string value)
{
#pragma warning disable S4036 // Dev tool: runs the .NET SDK found on PATH, like the developer would.
    var start = new ProcessStartInfo("dotnet", ["user-secrets", "set", "--project", project])
#pragma warning restore S4036
    {
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    using var process = Process.Start(start)!;
    await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new Dictionary<string, string> { [key] = value }));
    process.StandardInput.Close();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
    {
        throw new InvalidOperationException($"dotnet user-secrets failed for {project}: {await process.StandardError.ReadToEndAsync()}");
    }
}
