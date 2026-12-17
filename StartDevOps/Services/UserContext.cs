using System.Security.Claims;

namespace StartDevOps.Services;

/// <summary>
/// Scoped-контекст текущего пользователя для Blazor-компонентов.
/// Заполняется в MainLayout после установления SignalR-соединения
/// (HttpContext недоступен внутри interactive-рендеринга).
/// </summary>
public class UserContext
{
    private readonly AuthService _authService;

    public UserContext(AuthService authService)
    {
        _authService = authService;
    }

    public UserProfile? CurrentUser { get; private set; }
    public string? Email { get; private set; }
    public bool IsAuthenticated => CurrentUser != null;
    public bool IsAdmin => CurrentUser?.IsAdmin == true;

    /// <summary>Восстанавливает профиль пользователя из claims-принципала.</summary>
    public async Task RestoreFromPrincipalAsync(ClaimsPrincipal principal)
    {
        var email = principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
        {
            CurrentUser = null;
            Email = null;
            return;
        }

        Email = email;
        CurrentUser = await _authService.GetByEmailAsync(email);

        // Пользователь вошёл, но профиля ещё нет (например, соединение установлено раньше /signin-google)
        if (CurrentUser == null && principal.Identity?.IsAuthenticated == true)
        {
            CurrentUser = await _authService.LoginOrCreateFromGoogleAsync(principal);
        }

        if (CurrentUser?.IsActive == false)
        {
            CurrentUser = null;
        }
    }

    public void Clear()
    {
        CurrentUser = null;
        Email = null;
    }
}
