using Marketplace.Api.Domain;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Seeding;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Infrastructure.Cli;

// Maintenance commands, run from api/src/Marketplace.Api:
//   dotnet run -- help
// Without a command, the API simply starts.
public static class Commands
{
    private const string Help = """
        Marketplace API commands (run in api/src/Marketplace.Api):

          dotnet run                                     Start the API
          dotnet run -- help                             Show this help
          dotnet run -- setup                            Update the database schema. With Seed:DevUsers=true also
                                                         create the test accounts and, if there are no ads yet,
                                                         Seed:DemoAds demo ads. docker compose runs this first.

          dotnet run -- seed:demo [--count 30] [--user name]
                                                         Demo users + ads with photos (count 1..200).
                                                         --user puts all ads on one existing user.
          dotnet run -- user:create --username x --email x@example.com [--password ...] [--role Premium,Admin]
                                                         Create a user (always a Seller; extra roles comma separated).
                                                         Without --password the dev password is used (Development only).
          dotnet run -- user:give-role --user x --role Premium
          dotnet run -- user:remove-role --user x --role Premium
                                                         --user accepts a user name or email.
          dotnet run -- user:set-password --user x --password ...
                                                         Set a new password (there is no email reset) and
                                                         sign the user out everywhere.
          dotnet run -- user:delete --user x --force     Delete an account with its ads, photos and messages.
                                                         The only way to delete an admin.
          dotnet run -- user:list [--search mar] [--take 20]
          dotnet run -- db:reset --force                 DEVELOPMENT ONLY: delete the database and uploaded
                                                         files, recreate the schema and the dev users.
        """;

    private static readonly string[] Names =
        ["help", "--help", "setup", "seed:demo", "seed-demo", "user:create", "user:give-role", "user:remove-role", "user:set-password", "user:delete", "user:list", "db:reset"];

    // True when the first argument is a command (the API then must not start).
    public static bool IsCommand(string[] args) => args.Length > 0 && Names.Contains(args[0], StringComparer.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        string command = args[0].ToLowerInvariant();

        if (command is "help" or "--help")
        {
            Console.WriteLine(Help);
            return 0;
        }

        try
        {
            if (command == "db:reset")
            {
                return await ResetAsync(app, args);
            }

            // Every other command needs an up-to-date schema.
            using var scope = app.Services.CreateScope();
            IServiceProvider services = scope.ServiceProvider;
            await services.GetRequiredService<AppDbContext>().Database.MigrateAsync();

            return command switch
            {
                "setup" => await SetupAsync(app, services),
                "seed:demo" or "seed-demo" => await SeedDemoAsync(services, args),
                "user:create" => await CreateUserAsync(app, services, args),
                "user:give-role" => await ChangeRoleAsync(services, args, add: true),
                "user:remove-role" => await ChangeRoleAsync(services, args, add: false),
                "user:set-password" => await SetPasswordAsync(services, args),
                "user:delete" => await DeleteUserAsync(services, args),
                "user:list" => await ListUsersAsync(services, args),
                _ => Fail($"Unknown command '{command}'. Run: dotnet run -- help"),
            };
        }
        catch (InvalidOperationException ex)
        {
            return Fail(ex.Message);
        }
    }

    // The schema is already up to date at this point (see RunAsync). Safe to run again: existing
    // accounts are kept, and demo ads are only added to an empty marketplace.
    private static async Task<int> SetupAsync(WebApplication app, IServiceProvider services)
    {
        if (!app.Configuration.GetValue<bool>("Seed:DevUsers"))
        {
            Console.WriteLine("The database is up to date. Demo data is off.");
            return 0;
        }

        if (app.Environment.IsProduction())
        {
            Console.WriteLine("WARNING: creating test accounts with a known password. Set DEMO_DATA=false on a real server.");
        }

        var seeder = services.GetRequiredService<DevSeeder>();
        await seeder.SeedUsersAsync();

        int demoAds = Math.Clamp(app.Configuration.GetValue("Seed:DemoAds", 30), 0, 200);

        if (demoAds > 0 && !await services.GetRequiredService<AppDbContext>().Ads.AnyAsync())
        {
            Console.WriteLine($"Adding {demoAds} demo ads with photos. This takes a minute the first time.");
            await seeder.SeedDemoAdsAsync(demoAds, null, CancellationToken.None);
        }

        Console.WriteLine("Setup done.");
        return 0;
    }

    private static async Task<int> SeedDemoAsync(IServiceProvider services, string[] args)
    {
        // "seed-demo 30" (positional) and "seed:demo --count 30" both work.
        string? countText = Option(args, "count") ?? (args.Length > 1 && !args[1].StartsWith('-') ? args[1] : null);
        int count = int.TryParse(countText, out int n) ? Math.Clamp(n, 1, 200) : 30;

        int created = await services.GetRequiredService<DevSeeder>().SeedDemoAdsAsync(count, Option(args, "user"), CancellationToken.None);
        Console.WriteLine($"Created {created} demo ads.");
        return 0;
    }

    private static async Task<int> CreateUserAsync(WebApplication app, IServiceProvider services, string[] args)
    {
        string? userName = Option(args, "username");
        string? email = Option(args, "email");

        if (userName is null || email is null)
        {
            return Fail("--username and --email are required. Example: dotnet run -- user:create --username anna --email anna@example.com --role Admin");
        }

        string? password = Option(args, "password");

        if (password is null)
        {
            if (!app.Environment.IsDevelopment())
            {
                return Fail("--password is required outside Development.");
            }

            password = services.GetRequiredService<DevSeeder>().Password;
        }

        // The same rules as registering on the site (reserved words like "admin" are allowed here).
        if (!AppUser.IsValidUserName(userName))
        {
            return Fail($"'{userName}' is not a valid user name: {AppUser.UserNameMin} to {AppUser.UserNameMax} letters or digits, with _ - . only between them.");
        }

        if (!TextRules.IsEmail(email))
        {
            return Fail($"'{email}' is not a valid email address.");
        }

        string[] extraRoles = ParseRoles(Option(args, "role"));
        var users = services.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = userName, Email = email, EmailConfirmed = true };

        IdentityResult result = await users.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            return Fail(string.Join(Environment.NewLine, result.Errors.Select(e => e.Description)));
        }

        await users.AddToRolesAsync(user, [Roles.Seller, .. extraRoles.Where(r => r != Roles.Seller)]);
        Console.WriteLine($"Created {userName} ({string.Join(", ", await users.GetRolesAsync(user))}).");
        return 0;
    }

    private static async Task<int> ChangeRoleAsync(IServiceProvider services, string[] args, bool add)
    {
        string? who = Option(args, "user");
        string? roleText = Option(args, "role");

        if (who is null || roleText is null)
        {
            return Fail($"--user and --role are required. Example: dotnet run -- user:{(add ? "give" : "remove")}-role --user anna --role Premium");
        }

        if (ParseRoles(roleText) is not [string role])
        {
            return Fail("Give one role at a time, for example --role Premium.");
        }

        var users = services.GetRequiredService<UserManager<AppUser>>();
        AppUser user = await FindUserAsync(users, who);

        IdentityResult result = add ? await users.AddToRoleAsync(user, role) : await users.RemoveFromRoleAsync(user, role);

        if (!result.Succeeded)
        {
            return Fail(string.Join(Environment.NewLine, result.Errors.Select(e => e.Description)));
        }

        // Signs the user out everywhere, so the new permissions apply immediately.
        await users.UpdateSecurityStampAsync(user);
        Console.WriteLine($"{user.UserName}: {string.Join(", ", await users.GetRolesAsync(user))}");
        return 0;
    }

    // For someone who forgot their password: the site sends no email, so an operator sets a new one
    // and tells them. The usual password rules apply, and every session of the user ends.
    private static async Task<int> SetPasswordAsync(IServiceProvider services, string[] args)
    {
        string? who = Option(args, "user");
        string? password = Option(args, "password");

        if (who is null || password is null)
        {
            return Fail("--user and --password are required. Example: dotnet run -- user:set-password --user anna --password 'N3w-password!'");
        }

        var users = services.GetRequiredService<UserManager<AppUser>>();
        AppUser user = await FindUserAsync(users, who);

        foreach (var validator in users.PasswordValidators)
        {
            if (await validator.ValidateAsync(users, user, password) is { Succeeded: false } invalid)
            {
                return Fail(string.Join(Environment.NewLine, invalid.Errors.Select(e => e.Description)));
            }
        }

        string token = await users.GeneratePasswordResetTokenAsync(user);
        IdentityResult result = await users.ResetPasswordAsync(user, token, password);

        if (!result.Succeeded)
        {
            return Fail(string.Join(Environment.NewLine, result.Errors.Select(e => e.Description)));
        }

        // ResetPasswordAsync already gave the user a new security stamp: every session has ended.
        await users.ResetAccessFailedCountAsync(user);
        Console.WriteLine($"New password set for {user.UserName}. They were signed out everywhere.");
        return 0;
    }

    private static async Task<int> DeleteUserAsync(IServiceProvider services, string[] args)
    {
        string? who = Option(args, "user");

        if (who is null)
        {
            return Fail("--user is required. Example: dotnet run -- user:delete --user anna --force");
        }

        AppUser user = await FindUserAsync(services.GetRequiredService<UserManager<AppUser>>(), who);

        if (!args.Contains("--force"))
        {
            return Fail($"This deletes {user.UserName} with all their ads, photos and messages. Confirm with --force.");
        }

        if (await services.GetRequiredService<AccountDeletion>().DeleteAsync(user, CancellationToken.None) is { } error)
        {
            return Fail(error);
        }

        Console.WriteLine($"Deleted {user.UserName}.");
        return 0;
    }

    private static async Task<int> ListUsersAsync(IServiceProvider services, string[] args)
    {
        var db = services.GetRequiredService<AppDbContext>();
        string? search = Option(args, "search");
        int take = int.TryParse(Option(args, "take"), out int t) ? Math.Clamp(t, 1, 100) : 20;

        IQueryable<AppUser> query = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            // Escaped like the admin panel's search: "a_b" finds that name, not "axb" too.
            string pattern = Features.Ads.AdQueries.LikeContains(search.Trim());
            query = query.Where(u => EF.Functions.ILike(u.UserName!, pattern, @"\") || EF.Functions.ILike(u.Email!, pattern, @"\"));
        }

        var rows = await query
            .OrderBy(u => u.UserName)
            .Take(take)
            .Select(u => new
            {
                u.UserName,
                u.Email,
                u.Status,
                Ads = u.Ads.Count,
                Roles = db.UserRoles.Where(ur => ur.UserId == u.Id).Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name).ToList(),
            })
            .ToListAsync();

        Console.WriteLine($"{"User",-20} {"Email",-30} {"Status",-8} {"Ads",4}  Roles");

        foreach (var u in rows)
        {
            Console.WriteLine($"{u.UserName,-20} {u.Email,-30} {u.Status,-8} {u.Ads,4}  {string.Join(", ", u.Roles)}");
        }

        Console.WriteLine($"{rows.Count} user(s).");
        return 0;
    }

    private static async Task<int> ResetAsync(WebApplication app, string[] args)
    {
        if (!app.Environment.IsDevelopment())
        {
            return Fail("db:reset only runs in Development.");
        }

        if (!args.Contains("--force"))
        {
            return Fail("This deletes ALL data and uploaded files. Confirm with: dotnet run -- db:reset --force");
        }

        using var scope = app.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        if (services.GetRequiredService<IFileStorage>() is LocalFileStorage local && Directory.Exists(local.RootPath))
        {
            foreach (string dir in Directory.GetDirectories(local.RootPath))
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        await services.GetRequiredService<DevSeeder>().SeedUsersAsync();
        Console.WriteLine("Database and uploads reset. Dev users created. Add demo ads with: dotnet run -- seed:demo");
        return 0;
    }

    // ------------------------------------------------------------------ helpers

    // Reads "--name value" or "--name=value".
    private static string? Option(string[] args, string name)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals($"--{name}", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                return args[i + 1];
            }

            if (args[i].StartsWith($"--{name}=", StringComparison.OrdinalIgnoreCase))
            {
                return args[i][(name.Length + 3)..];
            }
        }

        return null;
    }

    // "premium, admin" -> ["Premium", "Admin"]; unknown names are an error.
    private static string[] ParseRoles(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(r => Roles.All.FirstOrDefault(known => known.Equals(r, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Unknown role '{r}'. Use one of: {string.Join(", ", Roles.All)}."))
            .Distinct()
            .ToArray();

    private static async Task<AppUser> FindUserAsync(UserManager<AppUser> users, string userNameOrEmail) =>
        await users.FindByNameAsync(userNameOrEmail) ?? await users.FindByEmailAsync(userNameOrEmail)
            ?? throw new InvalidOperationException($"User '{userNameOrEmail}' not found.");

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
