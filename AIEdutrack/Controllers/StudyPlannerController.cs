
using System.Security.Claims;
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/study-planner")]
[Authorize]
public class StudyPlannerController : ControllerBase
{
    private readonly AppDbContext _context;

    public StudyPlannerController(AppDbContext context)
    {
        _context = context;
    }

    // Get the authenticated student's ID from the JWT.
    private bool TryGetStudentId(out int studentId)
    {
        studentId = 0;

        var value =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("studentId")
            ?? User.FindFirstValue("student_id")
            ?? User.FindFirstValue("sub");

        return int.TryParse(value, out studentId)
            && studentId > 0;
    }

    // Verify that the requested student owns this resource.
    private bool IsAuthorizedStudent(int studentId)
    {
        return TryGetStudentId(out var authenticatedId)
            && authenticatedId == studentId;
    }

    // GET: api/study-planner/student/1/tasks?date=2026-11-02
    // GET: api/study-planner/student/1/tasks?from=2026-11-02&to=2026-11-09
    [HttpGet("student/{studentId:int}/tasks")]
    public async Task<IActionResult> GetTasks(
        int studentId,
        [FromQuery] DateTime? date,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        if (!IsAuthorizedStudent(studentId))
            return Forbid();

        var query = _context.StudyTasks
            .AsNoTracking()
            .Where(t => t.StudentId == studentId);

        if (date.HasValue)
        {
            var selectedDate = date.Value.Date;

            query = query.Where(t =>
                t.StudyDate >= selectedDate &&
                t.StudyDate < selectedDate.AddDays(1));
        }
        else if (from.HasValue || to.HasValue)
        {
            if (!from.HasValue || !to.HasValue ||
                to.Value <= from.Value)
            {
                return BadRequest(new
                {
                    message = "Provide a valid from and to date range."
                });
            }

            query = query.Where(t =>
                t.StudyDate >= from.Value &&
                t.StudyDate < to.Value);
        }

        var tasks = await query
            .OrderBy(t => t.StudyDate)
            .ThenBy(t => t.StartTime)
            .ThenBy(t => t.Id)
            .Select(t => new
            {
                t.Id,
                t.Title,
                t.Subject,
                t.Description,
                t.StudyDate,
                t.StartTime,
                t.DurationMinutes,
                t.IsCompleted,
                t.ReminderAt,
                t.CreatedAt
            })
            .ToListAsync();

        return Ok(tasks);
    }

    // POST: api/study-planner/student/1/tasks
    [HttpPost("student/{studentId:int}/tasks")]
    public async Task<IActionResult> CreateTask(
        int studentId,
        [FromBody] StudyTaskRequest request)
    {
        if (!IsAuthorizedStudent(studentId))
            return Forbid();

        if (!await _context.Students.AnyAsync(
            s => s.Id == studentId))
        {
            return NotFound(new
            {
                message = "Student not found."
            });
        }

        var validationError = ValidateRequest(request);

        if (validationError != null)
            return BadRequest(new { message = validationError });

        var task = new StudyTask
        {
            StudentId = studentId,
            Title = request.Title.Trim(),
            Subject = request.Subject.Trim(),
            Description = request.Description?.Trim(),
            StudyDate = request.StudyDate.Date,
            StartTime = request.StartTime,
            DurationMinutes = request.DurationMinutes,
            ReminderAt = request.ReminderAt,
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow
        };

        _context.StudyTasks.Add(task);
        await _context.SaveChangesAsync();

        return Created(
            $"/api/study-planner/student/{studentId}/tasks",
            task);
    }

    // PUT: api/study-planner/student/1/tasks/5
    [HttpPut("student/{studentId:int}/tasks/{taskId:int}")]
    public async Task<IActionResult> UpdateTask(
        int studentId,
        int taskId,
        [FromBody] StudyTaskRequest request)
    {
        if (!IsAuthorizedStudent(studentId))
            return Forbid();

        var task = await _context.StudyTasks.FirstOrDefaultAsync(
            t => t.Id == taskId && t.StudentId == studentId);

        if (task == null)
        {
            return NotFound(new
            {
                message = "Study task not found."
            });
        }

        var validationError = ValidateRequest(request);

        if (validationError != null)
            return BadRequest(new { message = validationError });

        task.Title = request.Title.Trim();
        task.Subject = request.Subject.Trim();
        task.Description = request.Description?.Trim();
        task.StudyDate = request.StudyDate.Date;
        task.StartTime = request.StartTime;
        task.DurationMinutes = request.DurationMinutes;
        task.ReminderAt = request.ReminderAt;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Study task updated successfully.",
            task
        });
    }

    // PATCH: api/study-planner/student/1/tasks/5/complete
    [HttpPatch("student/{studentId:int}/tasks/{taskId:int}/complete")]
    public async Task<IActionResult> CompleteTask(
        int studentId,
        int taskId,
        [FromBody] CompleteStudyTaskRequest request)
    {
        if (!IsAuthorizedStudent(studentId))
            return Forbid();

        var task = await _context.StudyTasks.FirstOrDefaultAsync(
            t => t.Id == taskId && t.StudentId == studentId);

        if (task == null)
        {
            return NotFound(new
            {
                message = "Study task not found."
            });
        }

        task.IsCompleted = request.IsCompleted;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = task.IsCompleted
                ? "Task marked as completed."
                : "Task marked as pending.",
            task.Id,
            task.IsCompleted
        });
    }

    // DELETE: api/study-planner/student/1/tasks/5
    [HttpDelete("student/{studentId:int}/tasks/{taskId:int}")]
    public async Task<IActionResult> DeleteTask(
        int studentId,
        int taskId)
    {
        if (!IsAuthorizedStudent(studentId))
            return Forbid();

        var task = await _context.StudyTasks.FirstOrDefaultAsync(
            t => t.Id == taskId && t.StudentId == studentId);

        if (task == null)
        {
            return NotFound(new
            {
                message = "Study task not found."
            });
        }

        _context.StudyTasks.Remove(task);
        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Study task deleted successfully."
        });
    }

    // GET: api/study-planner/student/1/progress?from=2026-11-02&to=2026-11-09
    [HttpGet("student/{studentId:int}/progress")]
    public async Task<IActionResult> GetProgress(
        int studentId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        if (!IsAuthorizedStudent(studentId))
            return Forbid();

        if (from.HasValue != to.HasValue ||
            (from.HasValue && to <= from))
        {
            return BadRequest(new
            {
                message = "Provide a valid from and to date range."
            });
        }

        var query = _context.StudyTasks
            .AsNoTracking()
            .Where(t => t.StudentId == studentId);

        if (from.HasValue && to.HasValue)
        {
            query = query.Where(t =>
                t.StudyDate >= from.Value &&
                t.StudyDate < to.Value);
        }

        var tasks = await query
            .Select(t => new
            {
                t.DurationMinutes,
                t.IsCompleted
            })
            .ToListAsync();

        var total = tasks.Count;
        var completed = tasks.Count(t => t.IsCompleted);
        var pending = total - completed;

        var plannedMinutes = tasks.Sum(t => t.DurationMinutes);

        var completedMinutes = tasks
            .Where(t => t.IsCompleted)
            .Sum(t => t.DurationMinutes);

        var completionPercentage = total == 0
            ? 0
            : Math.Round(completed * 100.0 / total, 1);

        return Ok(new
        {
            totalTasks = total,
            completedTasks = completed,
            pendingTasks = pending,
            plannedMinutes,
            completedMinutes,
            completionPercentage
        });
    }

    private static string? ValidateRequest(
        StudyTaskRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return "Task title is required.";

        if (request.Title.Trim().Length > 150)
            return "Task title cannot exceed 150 characters.";

        if (request.Subject == null ||
            request.Subject.Trim().Length > 100)
            return "Subject cannot exceed 100 characters.";

        if (request.Description?.Length > 1000)
            return "Description cannot exceed 1000 characters.";

        if (request.DurationMinutes < 1 ||
            request.DurationMinutes > 1440)
            return "Duration must be between 1 and 1440 minutes.";

        if (request.StartTime.HasValue &&
            (request.StartTime.Value < TimeSpan.Zero ||
             request.StartTime.Value >= TimeSpan.FromDays(1)))
            return "Enter a valid start time.";

        return null;
    }
}

// Request model for creating and editing study tasks.
public class StudyTaskRequest
{
    public string Title { get; set; } = "";

    public string Subject { get; set; } = "";

    public string? Description { get; set; }

    public DateTime StudyDate { get; set; }

    public TimeSpan? StartTime { get; set; }

    public int DurationMinutes { get; set; } = 30;

    public DateTime? ReminderAt { get; set; }
}

// Request model for completing or reopening a task.
public class CompleteStudyTaskRequest
{
    public bool IsCompleted { get; set; }
}
