using Microsoft.EntityFrameworkCore;
using StartDevOps.Data;
using StartDevOps.Models;

namespace StartDevOps.Services;

/// <summary>
/// Сервис теоретических уроков и курсов (CRUD для администратора + чтение в разделе «Уроки»).
/// Курс — упорядоченный список уроков и лабораторных.
/// </summary>
public class CourseService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    public CourseService(IDbContextFactory<AppDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    // ---------- Теоретические уроки ----------

    public async Task<List<Lesson>> GetLessonsAsync()
    {
        using var db = _dbFactory.CreateDbContext();
        return await db.Lessons.OrderBy(l => l.Id).ToListAsync();
    }

    public async Task<Lesson?> GetLessonByIdAsync(int id)
    {
        using var db = _dbFactory.CreateDbContext();
        return await db.Lessons.FindAsync(id);
    }

    public async Task<List<Lesson>> GetLessonsByIdsAsync(IEnumerable<int> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0) return new List<Lesson>();

        using var db = _dbFactory.CreateDbContext();
        var lessons = await db.Lessons.Where(l => idList.Contains(l.Id)).ToListAsync();
        // сохраняем порядок из курса
        return idList
            .Select(id => lessons.FirstOrDefault(l => l.Id == id))
            .Where(l => l != null)
            .Select(l => l!)
            .ToList();
    }

    public async Task<Lesson> CreateLessonAsync(Lesson lesson)
    {
        using var db = _dbFactory.CreateDbContext();
        lesson.CreatedAt = DateTime.UtcNow;
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();
        return lesson;
    }

    public async Task<bool> UpdateLessonAsync(Lesson lesson)
    {
        using var db = _dbFactory.CreateDbContext();
        var existing = await db.Lessons.FindAsync(lesson.Id);
        if (existing == null) return false;

        existing.Title = lesson.Title;
        existing.Content = lesson.Content;
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteLessonAsync(int id)
    {
        using var db = _dbFactory.CreateDbContext();
        var existing = await db.Lessons.FindAsync(id);
        if (existing == null) return false;

        db.Lessons.Remove(existing);

        // Убираем ссылку на удалённый урок из всех курсов
        var courses = await db.Courses.ToListAsync();
        foreach (var course in courses)
        {
            var ids = course.GetLessonIds();
            if (ids.Remove(id))
            {
                course.LessonIds = ids;
                db.Entry(course).State = EntityState.Modified;
            }
        }

        await db.SaveChangesAsync();
        return true;
    }

    // ---------- Курсы ----------

    public async Task<List<Course>> GetCoursesAsync()
    {
        using var db = _dbFactory.CreateDbContext();
        return await db.Courses.OrderBy(c => c.Id).ToListAsync();
    }

    public async Task<Course?> GetCourseByIdAsync(int id)
    {
        using var db = _dbFactory.CreateDbContext();
        return await db.Courses.FindAsync(id);
    }

    public async Task<Course> CreateCourseAsync(Course course)
    {
        using var db = _dbFactory.CreateDbContext();
        course.CreatedAt = DateTime.UtcNow;
        db.Courses.Add(course);
        await db.SaveChangesAsync();
        return course;
    }

    public async Task<bool> UpdateCourseAsync(Course course)
    {
        using var db = _dbFactory.CreateDbContext();
        var existing = await db.Courses.FindAsync(course.Id);
        if (existing == null) return false;

        existing.Title = course.Title;
        existing.LessonIdsJson = course.LessonIdsJson;
        existing.LabIdsJson = course.LabIdsJson;
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteCourseAsync(int id)
    {
        using var db = _dbFactory.CreateDbContext();
        var existing = await db.Courses.FindAsync(id);
        if (existing == null) return false;

        db.Courses.Remove(existing);
        await db.SaveChangesAsync();
        return true;
    }
}
