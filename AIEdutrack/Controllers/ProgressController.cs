
using AIEdutrack.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProgressController : ControllerBase
{
    private readonly AppDbContext _context;

    public ProgressController(AppDbContext context)
    {
        _context = context;
    }

    // GET: api/Progress/student/1
    [HttpGet("student/{studentId:int}")]
    public async Task<IActionResult> GetStudentProgress(int studentId)
    {
        if (studentId <= 0)
        {
            return BadRequest(new
            {
                message = "Invalid student ID."
            });
        }

        var studentExists = await _context.Students
            .AnyAsync(s => s.Id == studentId);

        if (!studentExists)
        {
            return NotFound(new
            {
                message = "Student not found."
            });
        }

        // Only completed attempts are included.
        var attempts = await _context.TestAttempts
            .AsNoTracking()
            .Where(a =>
                a.StudentId == studentId &&
                a.Status == "Completed")
            .Join(
                _context.Tests.AsNoTracking(),
                attempt => attempt.TestId,
                test => test.Id,
                (attempt, test) => new
                {
                    AttemptId = attempt.Id,
                    attempt.TestId,
                    TestName = test.Subject + " - " + test.Topic,
                    attempt.Score,
                    attempt.TotalQuestions,
                    attempt.SubmittedAt,
                    attempt.AttemptedAt
                })
            .OrderByDescending(a =>
                a.SubmittedAt ?? a.AttemptedAt)
            .ToListAsync();

        int attemptedTests = attempts.Count;

        int totalCorrectAnswers = attempts.Sum(a =>
            a.Score);

        double averagePercentage = attempts.Count > 0
            ? attempts.Average(a =>
                a.TotalQuestions > 0
                    ? (double)a.Score / a.TotalQuestions * 100
                    : 0)
            : 0;

        double bestPercentage = attempts.Count > 0
            ? attempts.Max(a =>
                a.TotalQuestions > 0
                    ? (double)a.Score / a.TotalQuestions * 100
                    : 0)
            : 0;

        var testProgress = attempts.Select(a =>
        {
            double percentage = a.TotalQuestions > 0
                ? (double)a.Score / a.TotalQuestions * 100
                : 0;

            return new
            {
                attemptId = a.AttemptId,
                testId = a.TestId,
                testName = a.TestName,
                score = a.Score,
                totalQuestions = a.TotalQuestions,
                percentage = Math.Round(percentage, 2),
                attemptedAt = a.SubmittedAt ?? a.AttemptedAt
            };
        }).ToList();

        return Ok(new
        {
            overallProgress = new
            {
                attemptedTests,
                averagePercentage =
                    Math.Round(averagePercentage, 2),
                bestPercentage =
                    Math.Round(bestPercentage, 2),
                correctAnswers = totalCorrectAnswers
            },

            testProgress
        });
    }
}
