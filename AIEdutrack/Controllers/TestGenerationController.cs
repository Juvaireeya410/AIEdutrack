
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using System.Text.Json;
using UglyToad.PdfPig;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TestGenerationController : ControllerBase
{
    private readonly HttpClient _httpClient;
    private readonly AppDbContext _context;
    private readonly string _apiKey;

    public TestGenerationController(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        AppDbContext context)
    {
        _httpClient = httpClientFactory.CreateClient();
        _context = context;

        _apiKey = configuration["Gemini:ApiKey"]
            ?? throw new InvalidOperationException(
                "Gemini API key is not configured.");
    }

    // =========================================
    // GENERATE AI QUIZ
    // POST: api/TestGeneration/generate
    // =========================================

    [HttpPost("generate")]
    public async Task<IActionResult> GenerateTest(
        [FromBody] TestGenerationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.Topic) ||
            string.IsNullOrWhiteSpace(request.Difficulty))
        {
            return BadRequest(new
            {
                message = "Subject, topic and difficulty are required."
            });
        }

        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        if (request.QuestionCount < 1 || request.QuestionCount > 20)
            return BadRequest(new
            {
                message = "Question count must be between 1 and 20."
            });

        if (request.DurationSeconds < 5 ||
            request.DurationSeconds > 3600)
        {
            return BadRequest(new
            {
                message = "Duration must be between 5 and 3600 seconds."
            });
        }

        var classroomError = await ValidateClassroom(
            request.ClassroomId,
            request.TeacherId);

        if (classroomError != null)
            return classroomError;

        return await GenerateAndSaveQuiz(
            request.TeacherId,
            request.Subject,
            request.Topic,
            request.Difficulty,
            request.QuestionCount,
            request.DurationSeconds,
            null,
            request.ClassroomId);
    }

    // =========================================
    // GENERATE QUIZ FROM PDF
    // POST: api/TestGeneration/generate-from-pdf
    // =========================================

    [HttpPost("generate-from-pdf")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> GenerateFromPdf(
        [FromForm] TestGenerationPdfQuizRequest request)
    {
        if (request.File == null || request.File.Length == 0)
        {
            return BadRequest(new
            {
                message = "Please upload a PDF file."
            });
        }

        if (!string.Equals(
            Path.GetExtension(request.File.FileName),
            ".pdf",
            StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                message = "Only PDF files are supported."
            });
        }

        if (request.File.Length > 10 * 1024 * 1024)
        {
            return BadRequest(new
            {
                message = "PDF must be 10 MB or smaller."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.Topic) ||
            string.IsNullOrWhiteSpace(request.Difficulty))
        {
            return BadRequest(new
            {
                message = "Subject, topic and difficulty are required."
            });
        }

        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        if (request.QuestionCount < 1 || request.QuestionCount > 20)
        {
            return BadRequest(new
            {
                message = "Question count must be between 1 and 20."
            });
        }

        if (request.DurationSeconds < 5 ||
            request.DurationSeconds > 3600)
        {
            return BadRequest(new
            {
                message = "Duration must be between 5 and 3600 seconds."
            });
        }

        var classroomError = await ValidateClassroom(
            request.ClassroomId,
            request.TeacherId);

        if (classroomError != null)
            return classroomError;

        string extractedText;

        try
        {
            await using var stream = request.File.OpenReadStream();

            using var pdf = PdfDocument.Open(stream);

            extractedText = string.Join(
                "\n",
                pdf.GetPages().Select(page => page.Text));

            if (string.IsNullOrWhiteSpace(extractedText))
            {
                return BadRequest(new
                {
                    message = "No readable text found. Scanned PDFs require OCR."
                });
            }

            if (extractedText.Length > 30000)
                extractedText = extractedText[..30000];
        }
        catch (Exception ex) when (
            ex is InvalidOperationException ||
            ex is IOException ||
            ex is ArgumentException)
        {
            return BadRequest(new
            {
                message = "Could not read the PDF. Please check the file."
            });
        }

        return await GenerateAndSaveQuiz(
            request.TeacherId,
            request.Subject,
            request.Topic,
            request.Difficulty,
            request.QuestionCount,
            request.DurationSeconds,
            extractedText,
            request.ClassroomId);
    }

    // =========================================
    // VALIDATE CLASSROOM
    // =========================================

    private async Task<IActionResult?> ValidateClassroom(
        int? classroomId,
        int teacherId)
    {
        if (!classroomId.HasValue)
            return null;

        bool exists = await _context.Classrooms.AnyAsync(c =>
            c.Id == classroomId.Value &&
            c.TeacherId == teacherId);

        if (!exists)
        {
            return BadRequest(new
            {
                message = "Selected classroom does not exist or does not belong to this teacher."
            });
        }

        return null;
    }

    // =========================================
    // GENERATE AND SAVE QUIZ
    // =========================================

    private async Task<IActionResult> GenerateAndSaveQuiz(
        int teacherId,
        string subject,
        string topic,
        string difficulty,
        int questionCount,
        int durationSeconds,
        string? studyMaterial,
        int? classroomId)
    {
        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == teacherId);

        if (teacher == null)
        {
            return NotFound(new
            {
                message = "Teacher not found."
            });
        }

        var materialInstructions =
            string.IsNullOrWhiteSpace(studyMaterial)
            ? ""
            : $@"
Use only the following study material as the source for questions.
Do not introduce unrelated facts.

Study material:
{studyMaterial}";

        var prompt = $@"
Generate exactly {questionCount} multiple-choice questions.

Subject: {subject}
Topic: {topic}
Difficulty: {difficulty}

Rules:
1. Questions must be relevant to the subject and topic.
2. Each question must contain questionText, optionA, optionB,
   optionC, optionD and correctAnswer.
3. correctAnswer must be exactly A, B, C or D.
4. Exactly one option must be correct.
5. Other options must be plausible but incorrect.
6. Avoid duplicate questions.
7. Return valid JSON only, without Markdown or code fences.

{materialInstructions}

Required JSON format:

{{
  ""questions"": [
    {{
      ""questionText"": ""Question text"",
      ""optionA"": ""Option A"",
      ""optionB"": ""Option B"",
      ""optionC"": ""Option C"",
      ""optionD"": ""Option D"",
      ""correctAnswer"": ""A""
    }}
  ]
}}";

        try
        {
            using var httpRequest = new HttpRequestMessage(
                HttpMethod.Post,
                "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.1-flash-lite:generateContent");

            httpRequest.Headers.Add(
                "x-goog-api-key",
                _apiKey);

            httpRequest.Content = JsonContent.Create(new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = prompt }
                        }
                    }
                },
                generationConfig = new
                {
                    responseMimeType = "application/json",
                    temperature = 0.4
                }
            });

            using var response =
                await _httpClient.SendAsync(httpRequest);

            var responseBody =
                await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                return StatusCode(502, new
                {
                    message = "Gemini API request failed.",
                    providerStatus = (int)response.StatusCode,
                    providerError = responseBody.Length > 1500
                        ? responseBody[..1500]
                        : responseBody
                });
            }

            using var document =
                JsonDocument.Parse(responseBody);

            var root = document.RootElement;

            if (!root.TryGetProperty("candidates", out var candidates) ||
                candidates.GetArrayLength() == 0 ||
                !candidates[0].TryGetProperty("content", out var content) ||
                !content.TryGetProperty("parts", out var parts) ||
                parts.GetArrayLength() == 0 ||
                !parts[0].TryGetProperty("text", out var textElement))
            {
                return BadRequest(new
                {
                    message = "Gemini returned no usable questions."
                });
            }

            var aiText = textElement.GetString();

            if (string.IsNullOrWhiteSpace(aiText))
            {
                return BadRequest(new
                {
                    message = "Gemini returned an empty response."
                });
            }

            var generatedQuiz =
                JsonSerializer.Deserialize<TestGenerationQuizResponse>(
                    aiText,
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

            if (generatedQuiz?.Questions == null)
            {
                return BadRequest(new
                {
                    message = "Gemini response has no questions array."
                });
            }

            var validQuestions = generatedQuiz.Questions
                .Where(q =>
                    !string.IsNullOrWhiteSpace(q.QuestionText) &&
                    !string.IsNullOrWhiteSpace(q.OptionA) &&
                    !string.IsNullOrWhiteSpace(q.OptionB) &&
                    !string.IsNullOrWhiteSpace(q.OptionC) &&
                    !string.IsNullOrWhiteSpace(q.OptionD) &&
                    new[] { "A", "B", "C", "D" }.Contains(
                        q.CorrectAnswer?.Trim().ToUpperInvariant()))
                .ToList();

            if (validQuestions.Count != questionCount)
            {
                return BadRequest(new
                {
                    message = "Gemini returned an unexpected number of valid questions. Please try again."
                });
            }

            // DATABASE TRANSACTION

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var test = new Test
            {
                TeacherId = teacherId,
                ClassroomId = classroomId,
                Subject = subject.Trim(),
                Topic = topic.Trim(),
                Difficulty = difficulty.Trim(),
                QuestionCount = validQuestions.Count,
                DurationSeconds = durationSeconds,
                CreatedAt = DateTime.UtcNow
            };

            _context.Tests.Add(test);

            await _context.SaveChangesAsync();

            // SAVE QUESTIONS

            foreach (var q in validQuestions)
            {
                _context.Questions.Add(new Question
                {
                    TestId = test.Id,
                    QuestionText = q.QuestionText.Trim(),
                    OptionA = q.OptionA.Trim(),
                    OptionB = q.OptionB.Trim(),
                    OptionC = q.OptionC.Trim(),
                    OptionD = q.OptionD.Trim(),
                    CorrectAnswer = q.CorrectAnswer
                        .Trim()
                        .ToUpperInvariant(),
                    CreatedAt = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync();

            // =====================================
            // CREATE STUDENT NOTIFICATIONS
            // =====================================

            int notificationCount = 0;

            if (classroomId.HasValue)
            {
                var studentIds = await _context.ClassroomStudents
                    .Where(cs => cs.ClassroomId == classroomId.Value)
                    .Select(cs => cs.StudentId)
                    .Distinct()
                    .ToListAsync();

                var notifications = studentIds.Select(studentId =>
                    new Notification
                    {
                        StudentId = studentId,

                        Title = "New Quiz Available",

                        Message = $"A new {difficulty} quiz on {subject}: {topic} has been created.",

                        Type = "Quiz",

                        RelatedId = test.Id,

                        Link = "student-dashboard.html",

                        IsRead = false,

                        CreatedAt = DateTime.UtcNow
                    }).ToList();

                if (notifications.Count > 0)
                {
                    _context.Notifications.AddRange(notifications);

                    await _context.SaveChangesAsync();

                    notificationCount = notifications.Count;
                }
            }

            await transaction.CommitAsync();

            return Ok(new
            {
                message = studyMaterial == null
                    ? "AI quiz generated and saved successfully."
                    : "Quiz generated from PDF and saved successfully.",

                notificationCount = notificationCount,

                test = new
                {
                    id = test.Id,
                    teacherId = test.TeacherId,
                    classroomId = test.ClassroomId,
                    subject = test.Subject,
                    topic = test.Topic,
                    difficulty = test.Difficulty,
                    durationSeconds = test.DurationSeconds,
                    questionCount = test.QuestionCount
                },

                questions = validQuestions
            });
        }
        catch (JsonException)
        {
            return BadRequest(new
            {
                message = "Gemini returned invalid JSON. Please try again."
            });
        }
        catch (HttpRequestException)
        {
            return StatusCode(502, new
            {
                message = "Could not connect to Gemini API."
            });
        }
    }
}

// =========================================
// UNIQUE REQUEST AND RESPONSE CLASSES
// =========================================

public class TestGenerationRequest
{
    public int TeacherId { get; set; }

    public int? ClassroomId { get; set; }

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";

    public string Difficulty { get; set; } = "";

    public int QuestionCount { get; set; } = 10;

    public int DurationSeconds { get; set; } = 20;
}

public class TestGenerationPdfQuizRequest
{
    public IFormFile? File { get; set; }

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";

    public string Difficulty { get; set; } = "";

    public int TeacherId { get; set; }

    public int? ClassroomId { get; set; }

    public int QuestionCount { get; set; } = 10;

    public int DurationSeconds { get; set; } = 20;
}

public class TestGenerationQuizResponse
{
    public List<TestGenerationQuestion> Questions { get; set; } = new();
}

public class TestGenerationQuestion
{
    public string QuestionText { get; set; } = "";

    public string OptionA { get; set; } = "";

    public string OptionB { get; set; } = "";

    public string OptionC { get; set; } = "";

    public string OptionD { get; set; } = "";

    public string CorrectAnswer { get; set; } = "";
}
