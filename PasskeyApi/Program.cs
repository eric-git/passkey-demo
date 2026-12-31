using System.Text.Json;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PasskeyApi;
using PasskeyDb;

var builder = WebApplication.CreateBuilder(args);

// Configuration
var webUrl = builder.Configuration["App:WebUrl"]
    ?? throw new InvalidOperationException("Missing App:WebUrl");
var passkeyDomain = builder.Configuration["App:PasskeyDomain"]
    ?? throw new InvalidOperationException("Missing App:PasskeyDomain");
var defaultUserName = builder.Configuration["DefaultUser:Username"]
    ?? throw new InvalidOperationException("Missing DefaultUser:Username");
var defaultPassword = builder.Configuration["DefaultUser:Password"]
    ?? throw new InvalidOperationException("Missing DefaultUser:Password");
if (!Uri.TryCreate(webUrl, UriKind.Absolute, out var webUri) ||
    webUri.Scheme != Uri.UriSchemeHttps ||
    webUri.AbsolutePath != "/" ||
    !string.IsNullOrEmpty(webUri.Query) ||
    !string.IsNullOrEmpty(webUri.Fragment) ||
    !webUri.Host.Equals(passkeyDomain, StringComparison.OrdinalIgnoreCase) &&
    !webUri.Host.EndsWith("." + passkeyDomain, StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Invalid frontend URL or WebAuthn RP domain");
}

var allowedOrigin = webUri.GetLeftPart(UriPartial.Authority);
const int maxPasskeys = 10;

// Database
builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("Utopia")
        ?? throw new InvalidOperationException("Missing Utopia connection string"));
});

// Identity
builder.Services
    .AddIdentityCore<IdentityUser>(options =>
    {
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        options.User.RequireUniqueEmail = false;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddSignInManager();

// Custom passkey store
builder.Services.Replace(ServiceDescriptor.Scoped<IUserStore<IdentityUser>, CustomPasskeyStore>());

// Authentication
builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

// Authentication cookie
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.Domain = null;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events = new CookieAuthenticationEvents
    {
        OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        },
        OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
    };
});

// Passkey configuration
builder.Services.Configure<IdentityPasskeyOptions>(options =>
{
    options.ServerDomain = passkeyDomain;
    options.ValidateOrigin = context =>
    {
        var valid = string.Equals(context.Origin, allowedOrigin, StringComparison.OrdinalIgnoreCase);
        return ValueTask.FromResult(valid);
    };
});

// Authorization
builder.Services.AddAuthorization();

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("web", policy =>
    {
        policy
            .WithOrigins(allowedOrigin)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

// Create default user
using (var scope = app.Services.CreateScope())
{
    var users = scope.ServiceProvider
        .GetRequiredService<UserManager<IdentityUser>>();
    if (await users.FindByNameAsync(defaultUserName) is null)
    {
        var created = await users.CreateAsync(
            new IdentityUser
            {
                UserName = defaultUserName
            },
            defaultPassword);

        if (!created.Succeeded)
        {
            throw new InvalidOperationException(string.Join(", ", created.Errors.Select(x => x.Description)));
        }
    }
}

// Middleware
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseCors("web");
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (!string.IsNullOrEmpty(origin) &&
            !string.Equals(origin, allowedOrigin, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!HttpMethods.IsGet(context.Request.Method) &&
            !HttpMethods.IsHead(context.Request.Method) &&
            !HttpMethods.IsOptions(context.Request.Method) &&
            !string.Equals(origin, allowedOrigin, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }

    await next(context);
});
app.UseAuthentication();
app.UseAuthorization();

// Password login
app.MapPost("/api/login", async (LoginInput input, SignInManager<IdentityUser> signIn) =>
{
    if (string.IsNullOrWhiteSpace(input.Username) ||
        string.IsNullOrWhiteSpace(input.Password))
    {
        return Results.BadRequest(new
        {
            error = "Username and password are required"
        });
    }

    var result = await signIn.PasswordSignInAsync(input.Username, input.Password, isPersistent: false, lockoutOnFailure: true);
    if (result.IsLockedOut)
    {
        return Results.Problem(statusCode: StatusCodes.Status423Locked, title: "Account temporarily locked");
    }

    return result.Succeeded
        ? Results.Ok(new { ok = true })
        : Results.Unauthorized();
});

// Logout
app.MapPost("/api/logout", async (SignInManager<IdentityUser> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.Ok(new { ok = true });
})
.RequireAuthorization();

// Current user
app.MapGet("/api/me", async (HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null)
        return Results.Unauthorized();
    var keys = await users.GetPasskeysAsync(user);
    return Results.Ok(new
    {
        username = user.UserName,
        hasPasskey = keys.Count > 0,
        passkeyCount = keys.Count
    });
})
.RequireAuthorization();

// List passkeys
app.MapGet("/api/passkeys", async (HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null)
        return Results.Unauthorized();

    var keys = await users.GetPasskeysAsync(user);
    return Results.Ok(
        keys.Select(key => new
        {
            id = WebEncoders.Base64UrlEncode(key.CredentialId),

            name = key.Name
        }));
})
.RequireAuthorization();

// Rename passkey
app.MapPut("/api/passkeys/{id}/name", async (string id, RenameInput input, HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null)
        return Results.Unauthorized();
    var name = input.Name?.Trim();
    if (string.IsNullOrEmpty(name) ||
        name.Length > 100)
    {
        return Results.BadRequest(new
        {
            error = "Name must be 1-100 characters"
        });
    }

    byte[] credentialId;
    try
    {
        credentialId = WebEncoders.Base64UrlDecode(id);
    }
    catch (FormatException)
    {
        return Results.BadRequest(new
        {
            error = "Invalid credential ID"
        });
    }

    var key = await users.GetPasskeyAsync(user, credentialId);
    if (key is null)
        return Results.NotFound();

    key.Name = name;
    var result = await users.AddOrUpdatePasskeyAsync(user, key);
    return result.Succeeded
        ? Results.Ok(new { id, name })
        : Results.BadRequest(new
        {
            error = "Rename failed"
        });
})
.RequireAuthorization();

// Delete passkey
app.MapDelete("/api/passkeys/{id}", async (string id, HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null)
        return Results.Unauthorized();

    byte[] credentialId;
    try
    {
        credentialId = WebEncoders.Base64UrlDecode(id);
    }
    catch (FormatException)
    {
        return Results.BadRequest(new
        {
            error = "Invalid credential ID"
        });
    }

    var key = await users.GetPasskeyAsync(user, credentialId);
    if (key is null)
        return Results.NotFound();

    var result = await users.RemovePasskeyAsync(user, credentialId);
    return result.Succeeded
        ? Results.Ok(new { ok = true })
        : Results.BadRequest(new
        {
            error = "Removal failed"
        });
})
.RequireAuthorization();

// Passkey registration options
app.MapPost("/api/passkeys/register/options", async (HttpContext ctx, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null)
        return Results.Unauthorized();

    var keys = await users.GetPasskeysAsync(user);
    if (keys.Count >= maxPasskeys)
    {
        return Results.BadRequest(new
        {
            error = $"Maximum {maxPasskeys} passkeys allowed"
        });
    }

    var options = await signIn.MakePasskeyCreationOptionsAsync(
        new()
        {
            Id = await users.GetUserIdAsync(user),
            Name = user.UserName!,
            DisplayName = user.UserName!
        });
    return Results.Content(options, "application/json");
})
.RequireAuthorization();

// Passkey registration verification
app.MapPost("/api/passkeys/register/verify", async (JsonElement credential, HttpContext ctx, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null)
        return Results.Unauthorized();

    var keys = await users.GetPasskeysAsync(user);
    if (keys.Count >= maxPasskeys)
    {
        return Results.BadRequest(new
        {
            error = $"Maximum {maxPasskeys} passkeys allowed"
        });
    }

    var result = await signIn.PerformPasskeyAttestationAsync(credential.GetRawText());
    if (!result.Succeeded || result.Passkey is null)
    {
        return Results.BadRequest(new
        {
            error = "Passkey verification failed"
        });
    }

    var saved = await users.AddOrUpdatePasskeyAsync(user, result.Passkey);
    return saved.Succeeded
        ? Results.Ok(new
        {
            id = WebEncoders.Base64UrlEncode(result.Passkey.CredentialId)
        })
        : Results.BadRequest(new
        {
            error = "Could not save passkey"
        });
})
.RequireAuthorization();

// Passkey login options
app.MapPost("/api/passkeys/login/options", async (SignInManager<IdentityUser> signIn) =>
{
    var options = await signIn.MakePasskeyRequestOptionsAsync(null);
    return Results.Content(
        options,
        "application/json");
});

// Passkey login verification
app.MapPost("/api/passkeys/login/verify", async (JsonElement credential, SignInManager<IdentityUser> signIn) =>
{
    var result = await signIn.PasskeySignInAsync(credential.GetRawText());
    return result.Succeeded
        ? Results.Ok(new { ok = true })
        : Results.Unauthorized();
});

app.Run();