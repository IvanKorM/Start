using System.Text.Json;

namespace StartDevOps.Models;

/// <summary>
/// Курс — последовательность теоретических уроков и лабораторных работ
/// (создаётся администратором). Отображается в разделе «Уроки».
/// </summary>
public class Course
{
    public int Id { get; set; }

    /// <summary>Название курса</summary>
    public string Title { get; set; } = "";

    /// <summary>
    /// JSON-массив идентификаторов теоретических уроков в порядке прохождения.
    /// </summary>
    public string LessonIdsJson { get; set; } = "[]";

    /// <summary>
    /// JSON-массив идентификаторов лабораторных в порядке прохождения.
    /// </summary>
    public string LabIdsJson { get; set; } = "[]";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Список id уроков (не маппится на колонку БД)</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public List<int> LessonIds
    {
        get => GetLessonIds();
        set => LessonIdsJson = JsonSerializer.Serialize(value ?? new List<int>());
    }

    /// <summary>Список id лабораторных (не маппится на колонку БД)</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public List<int> LabIds
    {
        get => GetLabIds();
        set => LabIdsJson = JsonSerializer.Serialize(value ?? new List<int>());
    }

    public List<int> GetLessonIds()
    {
        try
        {
            return JsonSerializer.Deserialize<List<int>>(LessonIdsJson) ?? new List<int>();
        }
        catch
        {
            return new List<int>();
        }
    }

    public List<int> GetLabIds()
    {
        try
        {
            return JsonSerializer.Deserialize<List<int>>(LabIdsJson) ?? new List<int>();
        }
        catch
        {
            return new List<int>();
        }
    }
}
