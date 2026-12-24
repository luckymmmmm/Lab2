using LanChat.Web.Components;
using LanChat.Server;
using LanChat.Web.Services;
using LanChat.Contracts;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
// Щоб CSS і Blazor працювали при запуску через dotnet run у режимі Production.
builder.WebHost.UseStaticWebAssets();

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? Environment.GetEnvironmentVariable("LANCHAT_SQLSERVER")
    ?? ChatServer.DefaultConnectionString;

builder.Services.AddDbContext<ChatDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddRazorPages();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options => { options.LoginPath = "/account/login"; options.Cookie.Name = "LanChat.Web.Auth"; options.Cookie.HttpOnly = true; options.Cookie.SameSite = SameSiteMode.Lax; });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<MessageBus>();
builder.Services.AddScoped<WebChatService>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Тунель приймає HTTPS і передає запити сюди по HTTP.
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
    await db.Database.EnsureCreatedAsync();
    await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH('Chats', 'Name') IS NULL ALTER TABLE Chats ADD Name nvarchar(64) NULL");
    await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH('Chats', 'OwnerId') IS NULL ALTER TABLE Chats ADD OwnerId uniqueidentifier NULL");
    await db.Database.ExecuteSqlRawAsync("IF COL_LENGTH('Chats', 'IsGroup') IS NULL ALTER TABLE Chats ADD IsGroup bit NOT NULL CONSTRAINT DF_Chats_IsGroup DEFAULT 0");
    if (!await db.Chats.AnyAsync(x => x.Id == WellKnown.GeneralChatId))
    {
        db.Chats.Add(new ChatEntity { Id = WellKnown.GeneralChatId });
        await db.SaveChangesAsync();
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorPages();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
