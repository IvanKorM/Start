using System.ComponentModel.DataAnnotations;

namespace StartDevOps.Models;

public class UserProfile
{
    public int Id { get; set; }

    [MaxLength(100)]
    public string Username { get; set; } = "student";

    [MaxLength(200)]
    public string DisplayName { get; set; } = "Студент";

    /// <summary>Email из Google-аккаунта (уникальный идентификатор пользователя)</summary>
    [MaxLength(200)]
    public string Email { get; set; } = "";

    /// <summary>Субъект OpenID Connect (Google user id)</summary>
    [MaxLength(100)]
    public string SubjectId { get; set; } = "";

    /// <summary>Является ли пользователь администратором</summary>
    public bool IsAdmin { get; set; } = false;

    /// <summary>Активен ли аккаунт (админ может блокировать пользователей)</summary>
    public bool IsActive { get; set; } = true;

    public DateTime LastLoginAt { get; set; }

    public string AvatarUrl { get; set; } = "";
    public int CompletedLessons { get; set; } = 0;
    public int TotalPracticeTime { get; set; } = 0; // minutes
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
