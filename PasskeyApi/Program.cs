using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PasskeyApi;
using PasskeyDb;

var builder = WebApplication.CreateBuilder(args);
var apiUrl = builder.Configuration["app:apiUrl"]
    ?? throw new InvalidOperationException("Missing app:apiUrl");
var webUrl = builder.Configuration["app:webUrl"]
    ?? throw new InvalidOperationException("Missing app:webUrl");
var passkeyDomain = builder.Configuration["app:passkeyDomain"]
    ?? throw new InvalidOperationException("Missing app:passkeyDomain");
var defaultUserName = builder.Configuration["defaultUser:username"]
    ?? throw new InvalidOperationException("Missing defaultUser:username");
var defaultPassword = builder.Configuration["defaultUser:password"]
    ?? throw new InvalidOperationException("Missing defaultUser:password");
builder.WebHost.UseUrls(apiUrl);
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Utopia")
?? throw new InvalidOperationException("Missing Utopia connection string")));
builder.Services.AddIdentityCore<IdentityUser>(o =>
{
    o.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
    o.User.RequireUniqueEmail = false;
    o.Password.RequiredLength = 8;
    o.Password.RequireNonAlphanumeric = false;
    o.Lockout.MaxFailedAccessAttempts = 5;
}).AddSignInManager();
builder.Services.Replace(ServiceDescriptor.Scoped<IUserStore<IdentityUser>, CustomPasskeyStore>());
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});
builder.Services.Configure<IdentityPasskeyOptions>(o => o.ServerDomain = passkeyDomain);
builder.Services.AddAuthorization();
builder.Services.AddCors(o => o.AddPolicy("web", p => p.WithOrigins(webUrl)
.AllowAnyHeader()
.AllowAnyMethod()
.AllowCredentials()));

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
    if (await users.FindByNameAsync(defaultUserName) is null)
    {
        var created = await users.CreateAsync(new IdentityUser { UserName = defaultUserName }, defaultPassword);
        if (!created.Succeeded)
        {
            throw new Exception(string.Join(", ", created.Errors.Select(x => x.Description)));
        }
    }
}
app.UseCors("web");
app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/api/login", async (LoginInput input, SignInManager<IdentityUser> signIn) =>
{
    var result = await signIn.PasswordSignInAsync(input.Username, input.Password, false, lockoutOnFailure: true);
    return result.Succeeded ? Results.Ok(new { ok = true }) : Results.Unauthorized();
});

app.MapPost("/api/logout", async (SignInManager<IdentityUser> signIn) =>
 {
     await signIn.SignOutAsync();
     return Results.Ok(new { ok = true });
 }).RequireAuthorization();

app.MapGet("/api/me", async (HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null) return Results.Unauthorized();
    var keys = await users.GetPasskeysAsync(user);
    return Results.Ok(new { username = user.UserName, hasPasskey = keys.Count > 0, passkeyCount = keys.Count });
}).RequireAuthorization();

app.MapGet("/api/passkeys", async (HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null) return Results.Unauthorized();
    var keys = await users.GetPasskeysAsync(user);
    return Results.Ok(keys.Select(k => new { id = WebEncoders.Base64UrlEncode(k.CredentialId), name = k.Name }));
}).RequireAuthorization();

app.MapPut("/api/passkeys/{id}/name", async (string id, RenameInput input, HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null) return Results.Unauthorized();
    var name = input.Name?.Trim();
    if (string.IsNullOrEmpty(name) || name.Length > 100) return Results.BadRequest(new { error = "Name must be 1-100 characters" });
    byte[] credentialId;
    try { credentialId = WebEncoders.Base64UrlDecode(id); } catch (FormatException) { return Results.BadRequest(new { error = "Invalid credential ID" }); }
    var key = await users.GetPasskeyAsync(user, credentialId);
    if (key is null) return Results.NotFound();
    key.Name = name;
    var result = await users.AddOrUpdatePasskeyAsync(user, key);
    return result.Succeeded ? Results.Ok(new { id, name }) : Results.BadRequest(new { error = "Rename failed" });
}).RequireAuthorization();

app.MapDelete("/api/passkeys/{id}", async (string id, HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User);
    if (user is null) return Results.Unauthorized();
    byte[] credentialId;
    try { credentialId = WebEncoders.Base64UrlDecode(id); }
    catch (FormatException) { return Results.BadRequest(new { error = "Invalid credential ID" }); }
    if (await users.GetPasskeyAsync(user, credentialId) is null) return Results.NotFound();
    var result = await users.RemovePasskeyAsync(user, credentialId);
    return result.Succeeded ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error = "Removal failed" });
}).RequireAuthorization();

app.MapPost("/api/passkeys/register/options", async (HttpContext ctx, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) =>
{
    var user = (await users.GetUserAsync(ctx.User))!;
    var options = await signIn.MakePasskeyCreationOptionsAsync(new() { Id = await users.GetUserIdAsync(user), Name = user.UserName!, DisplayName = user.UserName! });
    return Results.Content(options, "application/json");
}).RequireAuthorization();

app.MapPost("/api/passkeys/register/verify", async (JsonElement credential, HttpContext ctx, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) =>
{
    var user = (await users.GetUserAsync(ctx.User))!;
    var result = await signIn.PerformPasskeyAttestationAsync(credential.GetRawText());
    if (!result.Succeeded) return Results.BadRequest(new { error = "Passkey verification failed" });
    var saved = await users.AddOrUpdatePasskeyAsync(user, result.Passkey);
    return saved.Succeeded ? Results.Ok(new { id = WebEncoders.Base64UrlEncode(result.Passkey.CredentialId) }) : Results.BadRequest(new { error = "Could not save passkey" });
}).RequireAuthorization();

app.MapPost("/api/passkeys/login/options", async (SignInManager<IdentityUser> signIn) =>
{
    var options = await signIn.MakePasskeyRequestOptionsAsync(null);
    return Results.Content(options, "application/json");
});

app.MapPost("/api/passkeys/login/verify", async (JsonElement credential, SignInManager<IdentityUser> signIn) =>
{
    var result = await signIn.PasskeySignInAsync(credential.GetRawText());
    return result.Succeeded ? Results.Ok(new { ok = true }) : Results.Unauthorized();
});
app.Run();
