namespace StartDevOps.Models;

/// <summary>
/// Теоретический урок (создаётся администратором).
/// Состоит из названия и текстового контента.
/// </summary>
public class Lesson
{
    public int Id { get; set; }

    /// <summary>Название урока</summary>
    public string Title { get; set; } = "";

    /// <summary>Контент урока (текст)</summary>
    public string Content { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
