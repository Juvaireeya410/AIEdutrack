
using System.Text.Json;
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TestAttemptController : ControllerBase
{
    private readonly AppDbContext _context;

    public TestAttemptController(AppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // QUICK TEST: CHECK CLASSROOM ACCESS
    // ==========================================

    private async Task<bool> HasClassroomAccess(
        int studentId, int testId)
    {
        var test = await _context.Tests
            .FirstOrDefaultAsync(t => t.Id == testId);

        if (test == null || !test.ClassroomId.HasValue)
            return false;

        return await _context.ClassroomStudents.AnyAsync(cs =>
            cs.StudentId == studentId &&
            cs.ClassroomId == test.ClassroomId.Value);
    }

    // ==========================================
    // QUICK TEST: AVAILABLE / PENDING / COMPLETED
    // GET: api/TestAttempt/quick-tests/1
    // ==========================================

    [HttpGet("quick-tests/{studentId:int}")]
    public async Task<IActionResult> GetQuickTests(int studentId)
    {
        if (studentId <= 0)
            return BadRequest(new { message = "Invalid student ID." });

        var studentExists = await _context.Students
            .AnyAsync(s => s.Id == studentId);

        if (!studentExists)
            return NotFound(new { message = "Student not found." });

        var classroomIds = await _context.ClassroomStudents
            .Where(cs => cs.StudentId == studentId)
            .Select(cs => cs.ClassroomId)
            .ToListAsync();

        var tests = await _context.Tests
            .Where(t => t.ClassroomId.HasValue &&
                        classroomIds.Contains(t.ClassroomId.Value))
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();

        var attempts = await _context.TestAttempts
            .Where(a => a.StudentId == studentId)
            .OrderByDescending(a => a.StartedAt)
            .ToListAsync();

        var available = new List<object>();
        var pending = new List<object>();
        var completed = new List<object>();

        foreach (var test in tests)
        {
            var testAttempts = attempts
                .Where(a => a.TestId == test.Id)
                .ToList();

            var pendingAttempt = testAttempts
                .FirstOrDefault(a => a.Status == "Pending");

            var completedAttempt = testAttempts
                .Where(a => a.Status == "Completed")
                .OrderByDescending(a => a.SubmittedAt)
                .FirstOrDefault();

            var testInfo = new
            {
                testId = test.Id,
                subject = test.Subject,
                topic = test.Topic,
                difficulty = test.Difficulty,
                questionCount = test.QuestionCount,
                durationSeconds = test.QuestionDurationSeconds,
                createdAt = test.CreatedAt
            };

            if (pendingAttempt != null)
            {
                pending.Add(new
                {
                    test = testInfo,
                    attemptId = pendingAttempt.Id,
                    startedAt = pendingAttempt.StartedAt
                });
            }
            else if (completedAttempt != null)
            {
                completed.Add(new
                {
                    test = testInfo,
                    attemptId = completedAttempt.Id,
                    score = completedAttempt.Score,
                    totalQuestions = completedAttempt.TotalQuestions,
                    percentage = completedAttempt.TotalQuestions > 0
                        ? Math.Round(
                            (double)completedAttempt.Score /
                            completedAttempt.TotalQuestions * 100, 2)
                        : 0,
                    submittedAt = completedAttempt.SubmittedAt
                });
            }
            else
            {
                available.Add(testInfo);
            }
        }

        return Ok(new
        {
            available,
            pending,
            completed
        });
    }

    // ==========================================
    // QUICK TEST: START OR RESUME
    // POST: api/TestAttempt/quick-start
    // ==========================================

    [HttpPost("quick-start")]
    public async Task<IActionResult> StartQuickTest(
        [FromBody] QuickTestRequest request)
    {
        if (request.StudentId <= 0 || request.TestId <= 0)
            return BadRequest(new { message = "Invalid student or test ID." });

        if (!await HasClassroomAccess(request.StudentId, request.TestId))
            return Forbid();

        var test = await _context.Tests
            .FirstOrDefaultAsync(t => t.Id == request.TestId);

        if (test == null)
            return NotFound(new { message = "Test not found." });

        var questions = await _context.Questions
            .Where(q => q.TestId == request.TestId)
            .OrderBy(q => q.Id)
            .ToListAsync();

        if (questions.Count == 0)
            return BadRequest(new { message = "No questions found." });

        var attempt = await _context.TestAttempts
            .Where(a => a.StudentId == request.StudentId &&
                        a.TestId == request.TestId &&
                        a.Status == "Pending")
            .OrderByDescending(a => a.StartedAt)
            .FirstOrDefaultAsync();

        if (attempt == null)
        {
            var alreadyCompleted = await _context.TestAttempts.AnyAsync(a =>
                a.StudentId == request.StudentId &&
                a.TestId == request.TestId &&
                a.Status == "Completed");

            if (alreadyCompleted)
                return Conflict(new
                {
                    message = "This test has already been completed."
                });

            attempt = new TestAttempt
            {
                StudentId = request.StudentId,
                TestId = request.TestId,
                Status = "Pending",
                SavedAnswersJson = "{}",
                Score = 0,
                TotalQuestions = questions.Count,
                StartedAt = DateTime.UtcNow,
                AttemptedAt = DateTime.UtcNow
            };

            _context.TestAttempts.Add(attempt);
            await _context.SaveChangesAsync();
        }

        var savedAnswers = DeserializeAnswers(attempt.SavedAnswersJson);

        return Ok(new
        {
            message = "Test ready.",
            attemptId = attempt.Id,
            testId = test.Id,
            subject = test.Subject,
            topic = test.Topic,
            durationSeconds = test.QuestionDurationSeconds,
            status = attempt.Status,
            savedAnswers,
            questions = questions.Select(q => new
            {
                questionId = q.Id,
                questionText = q.QuestionText,
                optionA = q.OptionA,
                optionB = q.OptionB,
                optionC = q.OptionC,
                optionD = q.OptionD
            })
        });
    }

    // ==========================================
    // QUICK TEST: SAVE ANSWERS
    // POST: api/TestAttempt/quick-save
    // ==========================================

    [HttpPost("quick-save")]
    public async Task<IActionResult> SaveQuickAnswers(
        [FromBody] SaveQuickAnswersRequest request)
    {
        if (request.StudentId <= 0 || request.TestId <= 0)
            return BadRequest(new { message = "Invalid student or test ID." });

        if (!await HasClassroomAccess(request.StudentId, request.TestId))
            return Forbid();

        var attempt = await _context.TestAttempts
            .FirstOrDefaultAsync(a =>
                a.StudentId == request.StudentId &&
                a.TestId == request.TestId &&
                a.Status == "Pending");

        if (attempt == null)
            return NotFound(new { message = "Pending test not found." });

        var questionIds = await _context.Questions
            .Where(q => q.TestId == request.TestId)
            .Select(q => q.Id)
            .ToListAsync();

        var answers = request.Answers ?? new List<StudentAnswer>();

        if (answers.Any(a =>
            !questionIds.Contains(a.QuestionId) ||
            (!string.IsNullOrWhiteSpace(a.Answer) &&
             !new[] { "A", "B", "C", "D" }.Contains(
                 a.Answer.Trim().ToUpperInvariant()))))
        {
            return BadRequest(new
            {
                message = "Invalid question ID or answer option."
            });
        }

        var answerDictionary = answers
            .GroupBy(a => a.QuestionId)
            .ToDictionary(
                g => g.Key,
                g => g.Last().Answer.Trim().ToUpperInvariant());

        attempt.SavedAnswersJson =
            JsonSerializer.Serialize(answerDictionary);

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Answers saved successfully.",
            savedCount = answerDictionary.Count
        });
    }

    // ==========================================
    // QUICK TEST: RESUME PENDING TEST
    // GET: api/TestAttempt/quick-resume/1/5
    // ==========================================

    [HttpGet("quick-resume/{studentId:int}/{testId:int}")]
    public async Task<IActionResult> ResumeQuickTest(
        int studentId, int testId)
    {
        if (!await HasClassroomAccess(studentId, testId))
            return Forbid();

        var attempt = await _context.TestAttempts
            .FirstOrDefaultAsync(a =>
                a.StudentId == studentId &&
                a.TestId == testId &&
                a.Status == "Pending");

        if (attempt == null)
            return NotFound(new { message = "Pending test not found." });

        return Ok(new
        {
            attemptId = attempt.Id,
            testId = attempt.TestId,
            status = attempt.Status,
            savedAnswers = DeserializeAnswers(attempt.SavedAnswersJson)
        });
    }

    // ==========================================
    // EXISTING SUBMIT: JOIN QUIZ (PIN)
    // Existing endpoint retained.
    // POST: api/TestAttempt/submit
    // ==========================================

    [HttpPost("submit")]
    public async Task<IActionResult> SubmitTest(
        [FromBody] SubmitTestRequest request)
    {
        return await SubmitTestInternal(request, false);
    }

    // ==========================================
    // QUICK TEST: SUBMIT
    // POST: api/TestAttempt/quick-submit
    // ==========================================

    [HttpPost("quick-submit")]
    public async Task<IActionResult> SubmitQuickTest(
        [FromBody] SubmitTestRequest request)
    {
        return await SubmitTestInternal(request, true);
    }

    private async Task<IActionResult> SubmitTestInternal(
        SubmitTestRequest request, bool requireClassroomAccess)
    {
        if (request.StudentId <= 0 || request.TestId <= 0)
            return BadRequest(new
            {
                message = "Student ID and Test ID are required."
            });

        var student = await _context.Students
            .FirstOrDefaultAsync(s => s.Id == request.StudentId);

        if (student == null)
            return NotFound(new { message = "Student not found." });

        var test = await _context.Tests
            .FirstOrDefaultAsync(t => t.Id == request.TestId);

        if (test == null)
            return NotFound(new { message = "Test not found." });

        if (requireClassroomAccess &&
            !await HasClassroomAccess(request.StudentId, request.TestId))
            return Forbid();

        var questions = await _context.Questions
            .Where(q => q.TestId == request.TestId)
            .OrderBy(q => q.Id)
            .ToListAsync();

        if (questions.Count == 0)
            return BadRequest(new
            {
                message = "No questions found for this test."
            });

        var submittedAnswers = request.Answers ?? new List<StudentAnswer>();

        if (requireClassroomAccess)
        {
            var pendingAttempt = await _context.TestAttempts
                .FirstOrDefaultAsync(a =>
                    a.StudentId == request.StudentId &&
                    a.TestId == request.TestId &&
                    a.Status == "Pending");

            if (pendingAttempt == null)
                return BadRequest(new
                {
                    message = "Start the test before submitting."
                });

            if (await _context.TestAttempts.AnyAsync(a =>
                a.StudentId == request.StudentId &&
                a.TestId == request.TestId &&
                a.Status == "Completed"))
                return Conflict(new
                {
                    message = "This test has already been completed."
                });
        }

        var answerReview = questions.Select(question =>
        {
            var submitted = submittedAnswers
                .FirstOrDefault(a => a.QuestionId == question.Id);

            var selectedAnswer = submitted?.Answer?.Trim() ?? "";
            var correctAnswer = question.CorrectAnswer?.Trim() ?? "";

            bool isCorrect =
                !string.IsNullOrWhiteSpace(selectedAnswer) &&
                selectedAnswer.Equals(
                    correctAnswer,
                    StringComparison.OrdinalIgnoreCase);

            return new
            {
                questionId = question.Id,
                questionText = question.QuestionText,
                optionA = question.OptionA,
                optionB = question.OptionB,
                optionC = question.OptionC,
                optionD = question.OptionD,
                selectedAnswer,
                selectedAnswerText = GetOptionText(question, selectedAnswer),
                correctAnswer,
                correctAnswerText = GetOptionText(question, correctAnswer),
                isCorrect,
                isUnanswered = string.IsNullOrWhiteSpace(selectedAnswer)
            };
        }).ToList();

        int score = answerReview.Count(a => a.isCorrect);
        int wrongAnswers = answerReview.Count(a =>
            !a.isCorrect && !a.isUnanswered);
        int unanswered = answerReview.Count(a => a.isUnanswered);

        var attempt = await _context.TestAttempts
            .FirstOrDefaultAsync(a =>
                a.StudentId == request.StudentId &&
                a.TestId == request.TestId &&
                a.Status == "Pending");

        if (attempt == null)
        {
            attempt = new TestAttempt
            {
                StudentId = request.StudentId,
                TestId = request.TestId,
                StartedAt = DateTime.UtcNow
            };

            _context.TestAttempts.Add(attempt);
        }

        attempt.Score = score;
        attempt.TotalQuestions = questions.Count;
        attempt.Status = "Completed";
        attempt.SubmittedAt = DateTime.UtcNow;
        attempt.AttemptedAt = DateTime.UtcNow;
        attempt.SavedAnswersJson = JsonSerializer.Serialize(
            submittedAnswers.ToDictionary(
                a => a.QuestionId.ToString(),
                a => a.Answer ?? ""));

        await _context.SaveChangesAsync();

        double percentage = (double)score / questions.Count * 100;

        var attemptRows = await _context.TestAttempts
            .Where(a => a.TestId == request.TestId &&
                        a.Status == "Completed")
            .Join(
                _context.Students,
                a => a.StudentId,
                s => s.Id,
                (a, s) => new
                {
                    a.StudentId,
                    studentName = s.Name,
                    a.Score,
                    a.TotalQuestions,
                    a.AttemptedAt
                })
            .ToListAsync();

        var leaderboard = attemptRows
            .GroupBy(a => new { a.StudentId, a.studentName })
            .Select(g => g
                .OrderByDescending(a => a.Score)
                .ThenByDescending(a => a.AttemptedAt)
                .First())
            .OrderByDescending(a => a.Score)
            .ThenBy(a => a.AttemptedAt)
            .Take(20)
            .Select((a, index) => new
            {
                rank = index + 1,
                studentId = a.StudentId,
                studentName = a.studentName,
                score = a.Score,
                totalQuestions = a.TotalQuestions,
                percentage = a.TotalQuestions > 0
                    ? Math.Round((double)a.Score / a.TotalQuestions * 100, 2)
                    : 0
            })
            .ToList();

        return Ok(new
        {
            message = "Test submitted successfully.",
            attemptId = attempt.Id,
            testId = test.Id,
            score,
            totalQuestions = questions.Count,
            percentage = Math.Round(percentage, 2),
            correctAnswers = score,
            wrongAnswers,
            unanswered,
            answerReview,
            leaderboard
        });
    }

    private static Dictionary<int, string> DeserializeAnswers(string? json)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json))
                return new Dictionary<int, string>();

            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(json);

            return raw?.Where(x => int.TryParse(x.Key, out _))
                .ToDictionary(x => int.Parse(x.Key), x => x.Value)
                ?? new Dictionary<int, string>();
        }
        catch
        {
            return new Dictionary<int, string>();
        }
    }

    private static string? GetOptionText(Question question, string answer)
    {
        return answer.Trim().ToUpperInvariant() switch
        {
            "A" => question.OptionA,
            "B" => question.OptionB,
            "C" => question.OptionC,
            "D" => question.OptionD,
            _ => null
        };
    }
}

// ==========================================
// REQUEST MODELS
// ==========================================

public class QuickTestRequest
{
    public int StudentId { get; set; }
    public int TestId { get; set; }
}

public class SaveQuickAnswersRequest
{
    public int StudentId { get; set; }
    public int TestId { get; set; }
    public List<StudentAnswer> Answers { get; set; } = new();
}

public class SubmitTestRequest
{
    public int StudentId { get; set; }
    public int TestId { get; set; }
    public List<StudentAnswer> Answers { get; set; } = new();
}

public class StudentAnswer
{
    public int QuestionId { get; set; }
    public string Answer { get; set; } = "";
}
