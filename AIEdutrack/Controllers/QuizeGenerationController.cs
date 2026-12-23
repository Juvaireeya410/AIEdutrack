
using System.Text.RegularExpressions;
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class QuizGenerationController : ControllerBase
{
    private readonly AppDbContext _context;

    public QuizGenerationController(AppDbContext context)
    {
        _context = context;
    }

    // =====================================================
    // 1. GENERATE QUIZ FROM TOPIC
    // =====================================================

    [HttpPost("from-topic")]
    public async Task<IActionResult> GenerateFromTopic(
        [FromBody] TopicQuizRequest request)
    {
        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Invalid teacher." });

        if (request.ClassroomId <= 0)
            return BadRequest(new { message = "Please select a classroom." });

        if (string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.Topic))
        {
            return BadRequest(new
            {
                message = "Subject and topic are required."
            });
        }

        if (request.QuestionCount <= 0)
            return BadRequest(new
            {
                message = "Question count must be greater than zero."
            });

        // Verify teacher
        var teacherExists = await _context.Teachers
            .AnyAsync(t => t.Id == request.TeacherId);

        if (!teacherExists)
            return NotFound(new { message = "Teacher not found." });

        // Verify classroom belongs to this teacher
        var classroomExists = await _context.Classrooms
            .AnyAsync(c =>
                c.Id == request.ClassroomId &&
                c.TeacherId == request.TeacherId);

        if (!classroomExists)
            return BadRequest(new
            {
                message = "Invalid classroom or classroom does not belong to this teacher."
            });

        // Get question bank
        var bankQuestions = await _context.Questions
            .Where(q =>
                q.TestId > 0 &&
                q.QuestionText != "")
            .ToListAsync();

        var topicWords = request.Topic
            .ToLower()
            .Split(
                new[] { ' ', ',', '-', '_' },
                StringSplitOptions.RemoveEmptyEntries);

        var matchingQuestions = bankQuestions
            .Where(q =>
            {
                var questionText = q.QuestionText.ToLower();

                return topicWords.Any(word =>
                    questionText.Contains(word));
            })
            .OrderBy(q => Guid.NewGuid())
            .Take(request.QuestionCount)
            .ToList();

        if (matchingQuestions.Count == 0)
        {
            return BadRequest(new
            {
                message = "No matching questions found in Question Bank. Add questions for this topic first."
            });
        }

        // Create test
        var test = new Test
        {
            TeacherId = request.TeacherId,
            Subject = request.Subject,
            Topic = request.Topic,
            Difficulty = request.Difficulty,
            QuestionCount = matchingQuestions.Count,
            CreatedAt = DateTime.UtcNow
        };

        _context.Tests.Add(test);
        await _context.SaveChangesAsync();

        // Copy questions to new test
        foreach (var oldQuestion in matchingQuestions)
        {
            var newQuestion = new Question
            {
                TestId = test.Id,
                QuestionText = oldQuestion.QuestionText,
                OptionA = oldQuestion.OptionA,
                OptionB = oldQuestion.OptionB,
                OptionC = oldQuestion.OptionC,
                OptionD = oldQuestion.OptionD,
                CorrectAnswer = oldQuestion.CorrectAnswer,
                CreatedAt = DateTime.UtcNow
            };

            _context.Questions.Add(newQuestion);
        }

        await _context.SaveChangesAsync();

        // Send notification to classroom students
        await SendQuizNotifications(
            request.ClassroomId,
            test.Id,
            test.Subject,
            test.Topic
        );

        return Ok(new
        {
            message = "Quiz generated successfully. Notifications sent to students.",
            testId = test.Id,
            subject = test.Subject,
            topic = test.Topic,
            questionCount = test.QuestionCount
        });
    }


    // =====================================================
    // 2. GENERATE QUIZ FROM PDF
    // =====================================================

    [HttpPost("from-pdf")]
    [RequestSizeLimit(20_000_000)]
    public async Task<IActionResult> GenerateFromPdf(
        [FromForm] PdfQuizRequest request)
    {
        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Invalid teacher." });

        if (request.ClassroomId <= 0)
            return BadRequest(new { message = "Please select a classroom." });

        if (string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.Topic))
        {
            return BadRequest(new
            {
                message = "Subject and topic are required."
            });
        }

        if (request.QuestionCount <= 0)
            return BadRequest(new
            {
                message = "Question count must be greater than zero."
            });

        if (request.File == null || request.File.Length == 0)
            return BadRequest(new { message = "Please upload a PDF." });

        if (!request.File.FileName.EndsWith(
            ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                message = "Only PDF files are supported."
            });
        }

        // Verify teacher
        var teacherExists = await _context.Teachers
            .AnyAsync(t => t.Id == request.TeacherId);

        if (!teacherExists)
            return NotFound(new { message = "Teacher not found." });

        // Verify classroom belongs to this teacher
        var classroomExists = await _context.Classrooms
            .AnyAsync(c =>
                c.Id == request.ClassroomId &&
                c.TeacherId == request.TeacherId);

        if (!classroomExists)
            return BadRequest(new
            {
                message = "Invalid classroom or classroom does not belong to this teacher."
            });

        try
        {
            string extractedText;

            using (var stream = request.File.OpenReadStream())
            using (var pdf = PdfDocument.Open(stream))
            {
                extractedText = string.Join(
                    "\n",
                    pdf.GetPages().Select(p => p.Text)
                );
            }

            if (string.IsNullOrWhiteSpace(extractedText))
            {
                return BadRequest(new
                {
                    message = "Could not extract text from this PDF."
                });
            }

            var generatedQuestions = GenerateQuestionsFromText(
                extractedText,
                request.QuestionCount
            );

            if (generatedQuestions.Count == 0)
            {
                return BadRequest(new
                {
                    message = "Could not generate questions from this study material."
                });
            }

            // Create test
            var test = new Test
            {
                TeacherId = request.TeacherId,
                Subject = request.Subject,
                Topic = request.Topic,
                Difficulty = request.Difficulty,
                QuestionCount = generatedQuestions.Count,
                CreatedAt = DateTime.UtcNow
            };

            _context.Tests.Add(test);
            await _context.SaveChangesAsync();

            // Save generated questions
            foreach (var question in generatedQuestions)
            {
                question.TestId = test.Id;
                _context.Questions.Add(question);
            }

            await _context.SaveChangesAsync();

            // Send notification to classroom students
            await SendQuizNotifications(
                request.ClassroomId,
                test.Id,
                test.Subject,
                test.Topic
            );

            return Ok(new
            {
                message = "Quiz generated from PDF successfully. Notifications sent to students.",
                testId = test.Id,
                subject = test.Subject,
                topic = test.Topic,
                questionCount = generatedQuestions.Count
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                message = "PDF quiz generation failed.",
                error = ex.Message
            });
        }
    }


    // =====================================================
    // 3. SEND NOTIFICATIONS TO CLASSROOM STUDENTS
    // =====================================================

    private async Task SendQuizNotifications(
        int classroomId,
        int testId,
        string subject,
        string topic)
    {
        var studentIds = await _context.ClassroomStudents
            .Where(cs => cs.ClassroomId == classroomId)
            .Select(cs => cs.StudentId)
            .Distinct()
            .ToListAsync();

        foreach (var studentId in studentIds)
        {
            var notification = new Notification
            {
                StudentId = studentId,
                Title = "New Quiz Available!",
                Message = $"A new {subject} quiz on {topic} is available.",
                Type = "Quiz",
                RelatedId = testId,
                Link = $"/quick-test.html?testId={testId}",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };

            _context.Notifications.Add(notification);
        }

        await _context.SaveChangesAsync();
    }


    // =====================================================
    // 4. GENERATE QUESTIONS FROM PDF TEXT
    // =====================================================

    private List<Question> GenerateQuestionsFromText(
        string text,
        int requestedCount)
    {
        var result = new List<Question>();

        text = Regex.Replace(text, @"\s+", " ");

        var sentences = Regex.Split(
                text,
                @"(?<=[.!?])\s+")
            .Where(x => x.Length > 30)
            .ToList();

        foreach (var sentence in sentences)
        {
            if (result.Count >= requestedCount)
                break;

            var words = sentence
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length > 4)
                .ToList();

            if (words.Count < 6)
                continue;

            result.Add(new Question
            {
                QuestionText =
                    "Which statement is related to the study material?",

                OptionA = sentence.Trim(),
                OptionB = "It is unrelated to the topic.",
                OptionC = "It describes a different concept.",
                OptionD = "None of the above.",

                CorrectAnswer = "A",
                CreatedAt = DateTime.UtcNow
            });
        }

        return result;
    }
}


// =====================================================
// REQUEST MODELS
// =====================================================

public class TopicQuizRequest
{
    public int TeacherId { get; set; }

    public int ClassroomId { get; set; }

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";

    public string Difficulty { get; set; } = "Medium";

    public int QuestionCount { get; set; } = 10;
}


// If PdfQuizRequest already exists in another file,
// add ClassroomId to that class instead of creating a duplicate.
public class PdfQuizRequest
{
    public int TeacherId { get; set; }

    public int ClassroomId { get; set; }

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";

    public string Difficulty { get; set; } = "Medium";

    public int QuestionCount { get; set; } = 10;

    public IFormFile? File { get; set; }
}
