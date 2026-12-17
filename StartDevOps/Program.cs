using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using StartDevOps.Data;
using StartDevOps.Services;
using StartDevOps;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// SQLite Database
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

// Services
builder.Services.AddScoped<VmService>();
builder.Services.AddScoped<TerminalService>();
builder.Services.AddSingleton<TaskService>();
builder.Services.AddSingleton<CourseService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserContext>();

// Authentication: Google OAuth 2.0 + cookie session
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
var googleEnabled = !string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret);

var authBuilder = builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "StartDevOps.Auth";
        options.LoginPath = "/login";
        options.LogoutPath = "/logout";
        options.AccessDeniedPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;
    });

if (googleEnabled)
{
    authBuilder.AddGoogle(options =>
    {
        options.ClientId = googleClientId;
        options.ClientSecret = googleClientSecret;
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.Scope.Add("email");
        options.Scope.Add("profile");
        options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
        options.ClaimActions.MapJsonKey(ClaimTypes.Name, "name");
        options.ClaimActions.MapJsonKey("picture", "picture");
    });
}

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();

// Configuration
builder.Services.Configure<VmSettings>(builder.Configuration.GetSection("VmSettings"));

var app = builder.Build();

// Initialize database
using (var scope = app.Services.CreateScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
    using var db = dbFactory.CreateDbContext();
    db.Database.EnsureCreated();

    // Миграция для баз, созданных до появления полей лабораторных у задач
    try
    {
        db.Database.ExecuteSqlRaw(@"CREATE TABLE IF NOT EXISTS ""Laboratories"" (
            ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Laboratories"" PRIMARY KEY AUTOINCREMENT,
            ""Title"" TEXT NOT NULL,
            ""Description"" TEXT NOT NULL,
            ""TaskIdsJson"" TEXT NOT NULL,
            ""CreatedAt"" TEXT NOT NULL
        );");
    }
    catch { }

    try
    {
        db.Database.ExecuteSqlRaw(@"ALTER TABLE ""Tasks"" ADD COLUMN ""LabId"" INTEGER;");
    }
    catch { }

    try
    {
        db.Database.ExecuteSqlRaw(@"ALTER TABLE ""Tasks"" ADD COLUMN ""LabOrder"" INTEGER NOT NULL DEFAULT 0;");
    }
    catch { }

    // Миграция для баз, созданных до появления теоретических уроков и курсов
    try
    {
        db.Database.ExecuteSqlRaw(@"CREATE TABLE IF NOT EXISTS ""Lessons"" (
            ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Lessons"" PRIMARY KEY AUTOINCREMENT,
            ""Title"" TEXT NOT NULL,
            ""Content"" TEXT NOT NULL,
            ""CreatedAt"" TEXT NOT NULL
        );");
    }
    catch { }

    try
    {
        db.Database.ExecuteSqlRaw(@"CREATE TABLE IF NOT EXISTS ""Courses"" (
            ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Courses"" PRIMARY KEY AUTOINCREMENT,
            ""Title"" TEXT NOT NULL,
            ""LessonIdsJson"" TEXT NOT NULL,
            ""LabIdsJson"" TEXT NOT NULL,
            ""CreatedAt"" TEXT NOT NULL
        );");
    }
    catch { }

    // Миграция для баз, созданных до появления полей аутентификации в UserProfile
    string[] authMigrations =
    [
        @"ALTER TABLE ""UserProfiles"" ADD COLUMN ""Email"" TEXT NOT NULL DEFAULT '';",
        @"ALTER TABLE ""UserProfiles"" ADD COLUMN ""SubjectId"" TEXT NOT NULL DEFAULT '';",
        @"ALTER TABLE ""UserProfiles"" ADD COLUMN ""IsAdmin"" INTEGER NOT NULL DEFAULT 0;",
        @"ALTER TABLE ""UserProfiles"" ADD COLUMN ""IsActive"" INTEGER NOT NULL DEFAULT 1;",
        @"ALTER TABLE ""UserProfiles"" ADD COLUMN ""LastLoginAt"" TEXT NOT NULL DEFAULT '0001-01-01 00:00:00';",
        @"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_UserProfiles_Email"" ON ""UserProfiles"" (""Email"");",
    ];
    foreach (var sql in authMigrations)
    {
        try { db.Database.ExecuteSqlRaw(sql); } catch { }
    }

    // Seed: пользователь из AdminEmails автоматически становится администратором
    var authService = scope.ServiceProvider.GetRequiredService<AuthService>();
    foreach (var adminEmail in authService.AdminEmails)
    {
        var email = adminEmail.Trim();
        if (string.IsNullOrWhiteSpace(email)) continue;

        var admin = db.UserProfiles.FirstOrDefault(u => u.Email == email);
        if (admin == null)
        {
            db.UserProfiles.Add(new StartDevOps.Models.UserProfile
            {
                Email = email,
                Username = email.Split('@')[0],
                DisplayName = email.Split('@')[0],
                IsAdmin = true,
                IsActive = true,
            });
        }
        else if (!admin.IsAdmin)
        {
            admin.IsAdmin = true;
        }
    }
    try { db.SaveChanges(); } catch { }

    // Демо-режим: если Google OAuth не настроен, создаём тестового пользователя с cookie-входом
    if (!googleEnabled)
    {
        const string demoEmail = "demo@startdevops.local";
        var demo = db.UserProfiles.FirstOrDefault(u => u.Email == demoEmail);
        if (demo == null)
        {
            db.UserProfiles.Add(new StartDevOps.Models.UserProfile
            {
                Email = demoEmail,
                Username = "demo",
                DisplayName = "Демо-пользователь",
                IsAdmin = false,
                IsActive = true,
            });
            try { db.SaveChanges(); } catch { }
        }
    }

    // Seed примеров (самостоятельная задача + лабораторная из трёх шагов)
    var taskService = scope.ServiceProvider.GetRequiredService<TaskService>();
    taskService.SeedExampleTaskAsync().GetAwaiter().GetResult();
}

// Create workspace directory
var workspaceDir = builder.Configuration["VmSettings:WorkingDirectory"] ?? "/tmp/vm-workspace";
if (!Directory.Exists(workspaceDir))
{
    Directory.CreateDirectory(workspaceDir);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Вход через Google (только если OAuth настроен)
if (googleEnabled)
{
    app.MapGet("/auth/google", (HttpContext http, string? returnUrl) =>
    {
        var redirect = UrlEncoder.Default.Encode(returnUrl ?? "/");
        return Results.Redirect($"/connect/challenge?provider={GoogleDefaults.AuthenticationScheme}&returnUrl={redirect}");
    }).AllowAnonymous();

    // Промежуточный обработчик: забирает результат Google OAuth и выполняет cookie-вход
    app.MapGet("/connect/challenge", async (HttpContext http, AuthService authService, string? returnUrl) =>
    {
        var result = await http.AuthenticateAsync(GoogleDefaults.AuthenticationScheme);
        if (!result.Succeeded || result.Principal == null)
            return Results.Redirect("/login?error=google");

        var user = await authService.LoginOrCreateFromGoogleAsync(result.Principal);
        if (user == null)
            return Results.Redirect("/login?error=blocked");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.SubjectId.Length > 0 ? user.SubjectId : user.Email),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Email, user.Email),
            new("picture", user.AvatarUrl),
        };
        if (user.IsAdmin) claims.Add(new Claim(ClaimTypes.Role, "Admin"));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

        // Разрешаем только относительные returnUrl (защита от open redirect)
        var target = string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/') || returnUrl.StartsWith("//")
            ? "/"
            : returnUrl;

        return Results.Redirect(target);
    }).AllowAnonymous();
}

// Демо-вход (если Google не настроен): вход под демо-пользователем или демо-администратором
if (!googleEnabled)
{
    app.MapPost("/auth/demo-login", async (HttpContext http, AuthService authService, string email) =>
    {
        var user = await authService.GetByEmailAsync(email);
        if (user == null || !user.IsActive)
            return Results.Redirect("/login?error=demo");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Email),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Email, user.Email),
            new("picture", user.AvatarUrl),
        };
        if (user.IsAdmin) claims.Add(new Claim(ClaimTypes.Role, "Admin"));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
        return Results.Redirect("/");
    }).AllowAnonymous().DisableAntiforgery();
}

app.MapGet("/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).AllowAnonymous();

app.MapRazorComponents<StartDevOps.Components.App>()
    .AddInteractiveServerRenderMode();

app.Run();
