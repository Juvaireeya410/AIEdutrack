using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LiveQuizController : ControllerBase
{
    private readonly AppDbContext _context;

    public LiveQuizController(AppDbContext context)
    {
        _context = context;
    }


    // =========================================================
    // START LIVE QUIZ
    // POST: /api/LiveQuiz/start
    // =========================================================

    [HttpPost("start")]
    public async Task<IActionResult> StartLiveQuiz(
        [FromBody] StartLiveQuizRequest request)
    {
        if (request.TeacherId <= 0)
        {
            return BadRequest(new
            {
                message = "Invalid teacher."
            });
        }

        if (request.TestId <= 0)
        {
            return BadRequest(new
            {
                message = "Invalid test."
            });
        }


        // -----------------------------------------------------
        // CHECK TEACHER
        // -----------------------------------------------------

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == request.TeacherId);

        if (teacher == null)
        {
            return NotFound(new
            {
                message = "Teacher not found.",
                teacherId = request.TeacherId
            });
        }


        // -----------------------------------------------------
        // CHECK TEST
        // -----------------------------------------------------

        var test = await _context.Tests
            .FirstOrDefaultAsync(t => t.Id == request.TestId);

        if (test == null)
        {
            return NotFound(new
            {
                message = "Test not found.",
                testId = request.TestId
            });
        }


        // -----------------------------------------------------
        // CHECK TEST BELONGS TO TEACHER
        // -----------------------------------------------------

        if (test.TeacherId != request.TeacherId)
        {
            return Unauthorized(new
            {
                message =
                    "This quiz does not belong to the logged-in teacher."
            });
        }


        // -----------------------------------------------------
        // CHECK QUESTIONS
        // -----------------------------------------------------

        var questionCount = await _context.Questions
            .CountAsync(q => q.TestId == request.TestId);

        if (questionCount == 0)
        {
            return BadRequest(new
            {
                message =
                    "This quiz has no questions. Add questions before starting live quiz."
            });
        }


        // -----------------------------------------------------
        // END PREVIOUS ACTIVE SESSION FOR SAME TEST
        // -----------------------------------------------------

        var oldSessions = await _context.LiveQuizSessions
            .Where(x =>
                x.TestId == request.TestId &&
                x.IsActive)
            .ToListAsync();

        foreach (var oldSession in oldSessions)
        {
            oldSession.IsActive = false;
            oldSession.EndedAt = DateTime.UtcNow;
        }


        // -----------------------------------------------------
        // GENERATE UNIQUE GAME PIN
        // -----------------------------------------------------

        string gamePin;

        do
        {
            gamePin = Random.Shared
                .Next(100000, 1000000)
                .ToString();

        } while (
            await _context.LiveQuizSessions
                .AnyAsync(x =>
                    x.GamePin == gamePin &&
                    x.IsActive)
        );


        // -----------------------------------------------------
        // CREATE LIVE SESSION
        // -----------------------------------------------------

        var session = new LiveQuizSession
        {
            TestId = test.Id,
            GamePin = gamePin,
            IsActive = true,
            StartedAt = DateTime.UtcNow,
            EndedAt = null
        };


        _context.LiveQuizSessions.Add(session);

        await _context.SaveChangesAsync();


        // -----------------------------------------------------
        // RESPONSE
        // -----------------------------------------------------

        return Ok(new
        {
            message = "Live quiz started successfully.",

            sessionId = session.Id,

            gamePin = session.GamePin,

            testId = test.Id,

            teacherId = teacher.Id,

            teacherName = teacher.Name,

            subject = test.Subject,

            topic = test.Topic,

            difficulty = test.Difficulty,

            questionCount = questionCount,

            durationMinutes = test.DurationMinutes,

            startedAt = session.StartedAt,

            isActive = session.IsActive
        });
    }


    // =========================================================
    // JOIN LIVE QUIZ
    // GET: /api/LiveQuiz/join/123456
    // =========================================================

    [HttpGet("join/{gamePin}")]
    public async Task<IActionResult> JoinLiveQuiz(
        string gamePin,
        [FromQuery] int studentId)
    {
        if (string.IsNullOrWhiteSpace(gamePin))
        {
            return BadRequest(new
            {
                message = "Game PIN is required."
            });
        }

        if (studentId <= 0)
        {
            return BadRequest(new
            {
                message = "Student login is required. Please log in again."
            });
        }

        var studentExists = await _context.Students
            .AnyAsync(s => s.Id == studentId);

        if (!studentExists)
        {
            return Unauthorized(new
            {
                message = "Student not found. Please log in again."
            });
        }

        var session = await _context.LiveQuizSessions
            .FirstOrDefaultAsync(x =>
                x.GamePin == gamePin &&
                x.IsActive);

        if (session == null)
        {
            return NotFound(new
            {
                message = "No active live quiz found for this Game PIN."
            });
        }

        // A submitted attempt for this test means this student
        // cannot enter the same test again through another PIN.
        var alreadySubmitted = await _context.TestAttempts
            .AnyAsync(a =>
                a.TestId == session.TestId &&
                a.StudentId == studentId);

        if (alreadySubmitted)
        {
            return Conflict(new
            {
                alreadySubmitted = true,
                message = "Your quiz has already been submitted!"
            });
        }

        var test = await _context.Tests
            .FirstOrDefaultAsync(t => t.Id == session.TestId);

        if (test == null)
        {
            return NotFound(new
            {
                message = "Quiz not found."
            });
        }

        var questionCount = await _context.Questions
            .CountAsync(q => q.TestId == test.Id);

        return Ok(new
        {
            sessionId = session.Id,
            gamePin = session.GamePin,
            testId = test.Id,
            subject = test.Subject,
            topic = test.Topic,
            difficulty = test.Difficulty,
            questionCount = questionCount,
            durationMinutes = test.DurationMinutes,
            startedAt = session.StartedAt,
            isActive = session.IsActive
        });
    }


    // =========================================================
    // ACTIVE SESSION
    // GET: /api/LiveQuiz/active/1
    // =========================================================

    [HttpGet("active/{sessionId}")]
    public async Task<IActionResult> GetActiveSession(
        int sessionId)
    {
        var session =
            await _context.LiveQuizSessions
                .FirstOrDefaultAsync(x =>
                    x.Id == sessionId);


        if (session == null)
        {
            return NotFound(new
            {
                message = "Live quiz session not found."
            });
        }


        var test =
            await _context.Tests
                .FirstOrDefaultAsync(t =>
                    t.Id == session.TestId);


        if (test == null)
        {
            return NotFound(new
            {
                message = "Quiz not found."
            });
        }


        var participantCount =
            await _context.TestAttempts
                .Where(a =>
                    a.TestId == session.TestId)
                .Select(a => a.StudentId)
                .Distinct()
                .CountAsync();


        var leaderboardCount =
            await _context.TestAttempts
                .CountAsync(a =>
                    a.TestId == session.TestId);


        return Ok(new
        {
            sessionId = session.Id,

            gamePin = session.GamePin,

            testId = session.TestId,

            subject = test.Subject,

            topic = test.Topic,

            isActive = session.IsActive,

            startedAt = session.StartedAt,

            endedAt = session.EndedAt,

            participantCount = participantCount,

            leaderboardCount = leaderboardCount
        });
    }


    // =========================================================
    // END LIVE QUIZ
    // POST: /api/LiveQuiz/end/1
    // =========================================================

    [HttpPost("end/{sessionId}")]
    public async Task<IActionResult> EndLiveQuiz(
        int sessionId)
    {
        var session =
            await _context.LiveQuizSessions
                .FirstOrDefaultAsync(x =>
                    x.Id == sessionId);


        if (session == null)
        {
            return NotFound(new
            {
                message = "Live quiz session not found."
            });
        }


        session.IsActive = false;

        session.EndedAt = DateTime.UtcNow;


        await _context.SaveChangesAsync();


        return Ok(new
        {
            message = "Live quiz ended successfully.",

            sessionId = session.Id,

            gamePin = session.GamePin,

            isActive = session.IsActive,

            endedAt = session.EndedAt
        });
    }


    // =========================================================
    // LEADERBOARD
    // GET: /api/LiveQuiz/leaderboard/1
    // =========================================================

    [HttpGet("leaderboard/{sessionId}")]
    public async Task<IActionResult> GetLeaderboard(int sessionId)
    {
        var session = await _context.LiveQuizSessions
            .FirstOrDefaultAsync(s => s.Id == sessionId);

        if (session == null)
        {
            return NotFound(new
            {
                message = "Live quiz session not found."
            });
        }

        var leaderboard = await _context.TestAttempts
            .Where(a => a.TestId == session.TestId)
            .Join(
                _context.Students,
                attempt => attempt.StudentId,
                student => student.Id,
                (attempt, student) => new
                {
                    StudentId = student.Id,
                    StudentName = student.Name,
                    Score = attempt.Score,
                    TotalQuestions = attempt.TotalQuestions,
                    AttemptedAt = attempt.AttemptedAt
                })
            .GroupBy(x => new
            {
                x.StudentId,
                x.StudentName
            })
           .Select(g => new
           {
               studentId = g.Key.StudentId,
               studentName = g.Key.StudentName,

               score = g.Max(x => x.Score),

               totalQuestions = g
        .OrderByDescending(x => x.AttemptedAt)
        .Select(x => x.TotalQuestions)
        .FirstOrDefault(),

               attemptedAt = g.Max(x => x.AttemptedAt)
           })
.OrderByDescending(x => x.score)
.ThenBy(x => x.attemptedAt)
.Take(20)
.ToListAsync();

        var rankedLeaderboard = leaderboard
            .Select((x, index) => new
            {
                rank = index + 1,
                studentId = x.studentId,
                studentName = x.studentName,
                score = x.score,
                totalQuestions = x.totalQuestions,
                percentage = x.totalQuestions > 0
                    ? Math.Round(
                        (double)x.score / x.totalQuestions * 100,
                        2)
                    : 0,
                attemptedAt = x.attemptedAt
            })
            .ToList();

        return Ok(new
        {
            sessionId = session.Id,
            testId = session.TestId,
            leaderboard = rankedLeaderboard
        });
    }

    // =============================================================
    // REQUEST MODEL
    // =============================================================

    public class StartLiveQuizRequest
    {
        public int TeacherId { get; set; }

        public int TestId { get; set; }
    }
}