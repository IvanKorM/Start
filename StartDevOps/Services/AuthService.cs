using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StartDevOps.Data;

namespace StartDevOps.Services;

/// <summary>
/// Сервис аутентификации: регистрация/обновление профилей пользователей
/// после входа через Google и управление ролями (администратор).
/// </summary>
public class AuthService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IConfiguration _configuration;

    public AuthService(IDbContextFactory<AppDbContext> dbFactory, IConfiguration configuration)
    {
        _dbFactory = dbFactory;
        _configuration = configuration;
    }

    /// <summary>Список email-адресов, которые автоматически получают роль администратора.</summary>
    public IReadOnlyList<string> AdminEmails =>
        _configuration.GetSection("Authentication:AdminEmails").Get<string[]>()
        ?? Array.Empty<string>();

    public bool IsConfiguredAdminEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) &&
        AdminEmails.Any(a => string.Equals(a.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Создаёт или обновляет профиль пользователя по данным из Google-токена.
    /// Заблокированные пользователи не могут войти.
    /// </summary>
    public async Task<UserProfile?> LoginOrCreateFromGoogleAsync(ClaimsPrincipal principal)
    {
        var email = principal.FindFirstValue(ClaimTypes.Email)?.Trim();
        if (string.IsNullOrWhiteSpace(email))
            return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var user = await db.UserProfiles.FirstOrDefaultAsync(u => u.Email == email);
        var name = principal.FindFirstValue(ClaimTypes.Name);
        var picture = principal.FindFirstValue("picture");
        var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier);

        if (user == null)
        {
            user = new UserProfile
            {
                Email = email,
                Username = email.Split('@')[0],
                DisplayName = string.IsNullOrWhiteSpace(name) ? email : name!,
                AvatarUrl = picture ?? "",
                SubjectId = subject ?? "",
                IsAdmin = IsConfiguredAdminEmail(email),
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                LastLoginAt = DateTime.UtcNow,
            };
            db.UserProfiles.Add(user);
        }
        else
        {
            if (!user.IsActive)
                return null; // заблокированный аккаунт

            if (!string.IsNullOrWhiteSpace(name)) user.DisplayName = name!;
            if (!string.IsNullOrWhiteSpace(picture)) user.AvatarUrl = picture!;
            if (!string.IsNullOrWhiteSpace(subject)) user.SubjectId = subject!;
            // Админ-политика в конфиге имеет приоритет; снятие роли возможно только через админ-панель
            if (IsConfiguredAdminEmail(email)) user.IsAdmin = true;
            user.LastLoginAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
        return user;
    }

    public async Task<UserProfile?> GetByEmailAsync(string email)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.UserProfiles.FirstOrDefaultAsync(u => u.Email == email);
    }

    public async Task<List<UserProfile>> GetAllUsersAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.UserProfiles
            .OrderByDescending(u => u.LastLoginAt == default ? u.CreatedAt : u.LastLoginAt)
            .ToListAsync();
    }

    public async Task SetAdminAsync(int userId, bool isAdmin)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.UserProfiles.FindAsync(userId);
        if (user != null)
        {
            user.IsAdmin = isAdmin;
            await db.SaveChangesAsync();
        }
    }

    public async TaskSetActiveAsync(int userId, bool isActive)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var user = await db.UserProfiles.FindAsync(userId);
        if (user != null)
        {
            user.IsActive = isActive;
            await db.SaveChangesAsync();
        }
    }
}
