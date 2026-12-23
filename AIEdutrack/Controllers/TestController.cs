
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TestController : ControllerBase
{
    private readonly AppDbContext _context;

    public TestController(AppDbContext context)
    {
        _context = context;
    }

    private async Task<IActionResult?> ValidateClassroom(
        int? classroomId, int teacherId)
    {
        if (!classroomId.HasValue)
            return null;

        bool exists = await _context.Classrooms.AnyAsync(c =>
            c.Id == classroomId.Value && c.TeacherId == teacherId);

        if (!exists)
            return BadRequest(new
            {
                message = "Selected classroom does not exist or does not belong to this teacher."
            });

        return null;
    }

    private async Task CreateQuizNotifications(int? classroomId, Test test)
    {
        if (!classroomId.HasValue)
            return;

        var studentIds = await _context.ClassroomStudents
            .Where(cs => cs.ClassroomId == classroomId.Value)
            .Select(cs => cs.StudentId)
            .Distinct()
            .ToListAsync();

        var notifications = studentIds.Select(studentId => new Notification
        {
            StudentId = studentId,
            Title = "New Quiz Available",
            Message = $"A new {test.Difficulty} quiz on {test.Subject}: {test.Topic} has been created.",
            Type = "Quiz",
            RelatedId = test.Id,
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        }).ToList();

        if (notifications.Count > 0)
        {
            _context.Notifications.AddRange(notifications);
            await _context.SaveChangesAsync();
        }
    }

    // POST: api/Test
    [HttpPost]
    public async Task<IActionResult> CreateTest([FromBody] TestRequest request)
    {
        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Invalid teacher ID." });

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == request.TeacherId);

        if (teacher == null)
            return NotFound(new { message = "Teacher not found." });

        if (string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.Topic) ||
            string.IsNullOrWhiteSpace(request.Difficulty))
            return BadRequest(new
            {
                message = "Subject, topic and difficulty are required."
            });

        if (request.QuestionCount < 1 || request.QuestionCount > 50)
            return BadRequest(new
            {
                message = "Question count must be between 1 and 50."
            });

        if (request.DurationSeconds < 1 || request.DurationSeconds > 3600)
            return BadRequest(new
            {
                message = "Duration must be between 1 and 3600 seconds."
            });

        var classroomValidation = await ValidateClassroom(
            request.ClassroomId, request.TeacherId);

        if (classroomValidation != null)
            return classroomValidation;

        var test = new Test
        {
            TeacherId = request.TeacherId,
            ClassroomId = request.ClassroomId,
            Subject = request.Subject.Trim(),
            Topic = request.Topic.Trim(),
            Difficulty = request.Difficulty.Trim(),
            QuestionCount = request.QuestionCount,
            QuestionDurationSeconds = request.DurationSeconds,
            CreatedAt = DateTime.UtcNow
        };

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        _context.Tests.Add(test);
        await _context.SaveChangesAsync();

        await CreateQuizNotifications(request.ClassroomId, test);

        await transaction.CommitAsync();

        return Ok(new
        {
            message = "Test created successfully.",
            test = new
            {
                id = test.Id,
                teacherId = test.TeacherId,
                classroomId = test.ClassroomId,
                subject = test.Subject,
                topic = test.Topic,
                difficulty = test.Difficulty,
                questionCount = test.QuestionCount,
                durationSeconds = test.QuestionDurationSeconds,
                questionDurationSeconds = test.QuestionDurationSeconds,
                createdAt = test.CreatedAt
            }
        });
    }

    // POST: api/Test/manual
    [HttpPost("manual")]
    public async Task<IActionResult> CreateManualTest(
        [FromBody] ManualTestRequest request)
    {
        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Invalid teacher ID." });

        if (string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.Topic))
            return BadRequest(new
            {
                message = "Subject and topic are required."
            });

        if (request.Questions == null ||
            request.Questions.Count == 0)
            return BadRequest(new
            {
                message = "Add at least one question."
            });

        if (request.Questions.Count > 50)
            return BadRequest(new
            {
                message = "Maximum 50 questions are allowed."
            });

        if (request.DurationSeconds < 1 || request.DurationSeconds > 3600)
            return BadRequest(new
            {
                message = "Duration must be between 1 and 3600 seconds."
            });

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == request.TeacherId);

        if (teacher == null)
            return NotFound(new { message = "Teacher not found." });

        var classroomValidation = await ValidateClassroom(
            request.ClassroomId, request.TeacherId);

        if (classroomValidation != null)
            return classroomValidation;

        foreach (var q in request.Questions)
        {
            if (string.IsNullOrWhiteSpace(q.QuestionText) ||
                string.IsNullOrWhiteSpace(q.OptionA) ||
                string.IsNullOrWhiteSpace(q.OptionB) ||
                string.IsNullOrWhiteSpace(q.OptionC) ||
                string.IsNullOrWhiteSpace(q.OptionD) ||
                string.IsNullOrWhiteSpace(q.CorrectAnswer))
                return BadRequest(new
                {
                    message = "Every question must have text, four options and a correct answer."
                });

            var answer = q.CorrectAnswer.Trim().ToUpperInvariant();

            if (!new[] { "A", "B", "C", "D" }.Contains(answer))
                return BadRequest(new
                {
                    message = "Correct answer must be A, B, C or D."
                });
        }

        var test = new Test
        {
            TeacherId = request.TeacherId,
            ClassroomId = request.ClassroomId,
            Subject = request.Subject.Trim(),
            Topic = request.Topic.Trim(),
            Difficulty = string.IsNullOrWhiteSpace(request.Difficulty)
                ? "Medium" : request.Difficulty.Trim(),
            QuestionCount = request.Questions.Count,
            QuestionDurationSeconds = request.DurationSeconds,
            CreatedAt = DateTime.UtcNow
        };

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        _context.Tests.Add(test);
        await _context.SaveChangesAsync();

        foreach (var q in request.Questions)
        {
            _context.Questions.Add(new Question
            {
                TestId = test.Id,
                QuestionText = q.QuestionText.Trim(),
                OptionA = q.OptionA.Trim(),
                OptionB = q.OptionB.Trim(),
                OptionC = q.OptionC.Trim(),
                OptionD = q.OptionD.Trim(),
                CorrectAnswer = q.CorrectAnswer.Trim().ToUpperInvariant(),
                CreatedAt = DateTime.UtcNow
            });
        }

        await _context.SaveChangesAsync();

        await CreateQuizNotifications(request.ClassroomId, test);
        await transaction.CommitAsync();

        return Ok(new
        {
            message = "Manual quiz created successfully.",
            testId = test.Id,
            classroomId = test.ClassroomId,
            questionCount = test.QuestionCount,
            durationSeconds = test.QuestionDurationSeconds,
            questionDurationSeconds = test.QuestionDurationSeconds
        });
    }

    // GET: api/Test
    [HttpGet]
    public async Task<IActionResult> GetAllTests()
    {
        var tests = await _context.Tests
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();

        return Ok(tests);
    }

    // GET: api/Test/teacher/1
    [HttpGet("teacher/{teacherId:int}")]
    public async Task<IActionResult> GetTeacherTests(int teacherId)
    {
        if (teacherId <= 0)
            return BadRequest(new { message = "Invalid teacher ID." });

        var tests = await _context.Tests
            .AsNoTracking()
            .Where(t => t.TeacherId == teacherId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();

        return Ok(tests);
    }

    // DELETE: api/Test/1?teacherId=1
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteTest(
        int id, [FromQuery] int teacherId)
    {
        if (id <= 0 || teacherId <= 0)
            return BadRequest(new
            {
                message = "Invalid quiz or teacher ID."
            });

        var test = await _context.Tests.FirstOrDefaultAsync(t =>
            t.Id == id && t.TeacherId == teacherId);

        if (test == null)
            return NotFound(new
            {
                message = "Quiz not found, or it does not belong to this teacher."
            });

        var questions = await _context.Questions
            .Where(q => q.TestId == id)
            .ToListAsync();

        _context.Questions.RemoveRange(questions);
        _context.Tests.Remove(test);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new
            {
                message = "The quiz could not be deleted because related records may exist."
            });
        }

        return Ok(new { message = "Quiz deleted successfully.", id });
    }
}

public class TestRequest
{
    public int TeacherId { get; set; }
    public int? ClassroomId { get; set; }
    public string Subject { get; set; } = "";
    public string Topic { get; set; } = "";
    public string Difficulty { get; set; } = "";
    public int QuestionCount { get; set; }
    public int DurationSeconds { get; set; } = 20;
}

public class ManualTestRequest
{
    public int TeacherId { get; set; }
    public int? ClassroomId { get; set; }
    public string Subject { get; set; } = "";
    public string Topic { get; set; } = "";
    public string Difficulty { get; set; } = "Medium";
    public int DurationSeconds { get; set; } = 20;
    public List<ManualQuestionRequest> Questions { get; set; } = new();
}

public class ManualQuestionRequest
{
    public string QuestionText { get; set; } = "";
    public string OptionA { get; set; } = "";
    public string OptionB { get; set; } = "";
    public string OptionC { get; set; } = "";
    public string OptionD { get; set; } = "";
    public string CorrectAnswer { get; set; } = "";
}
