
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class FlashcardController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<FlashcardController> _logger;

    public FlashcardController(
        AppDbContext context,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<FlashcardController> logger)
    {
        _context = context;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    private bool TryGetStudentId(out int studentId)
    {
        var value =
            User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub")
            ?? User.FindFirstValue("studentId");

        return int.TryParse(value, out studentId) && studentId > 0;
    }

    [HttpGet("my")]
    public async Task<IActionResult> GetMyFlashcards(
        CancellationToken cancellationToken)
    {
        if (!TryGetStudentId(out var studentId))
        {
            return Unauthorized(new
            {
                message = "Student ID missing from token. Please log in again."
            });
        }

        var cards = await _context.Flashcards
            .AsNoTracking()
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                id = x.Id,
                subject = x.Subject,
                topic = x.Topic,
                front = x.Front,
                back = x.Back,
                createdAt = x.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            count = cards.Count,
            flashcards = cards
        });
    }

    [HttpPost("generate")]
    public async Task<IActionResult> GenerateFlashcards(
        [FromBody] GenerateFlashcardsRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetStudentId(out var studentId))
        {
            return Unauthorized(new
            {
                message = "Student ID missing from token. Please log in again."
            });
        }

        var subject = request.Subject?.Trim();
        var topic = request.Topic?.Trim();

        if (string.IsNullOrWhiteSpace(subject) ||
            string.IsNullOrWhiteSpace(topic))
        {
            return BadRequest(new
            {
                message = "Subject and topic are required."
            });
        }

        if (subject.Length > 100 || topic.Length > 160)
        {
            return BadRequest(new
            {
                message = "Subject or topic is too long."
            });
        }

        var apiKey = _configuration["Gemini:ApiKey"];
        var model = _configuration["Gemini:Model"];

        if (string.IsNullOrWhiteSpace(model))
            model = "gemini-2.5-flash";

        model = model.Trim();

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogError(
                "Gemini API key is missing from configuration.");

            return StatusCode(503, new
            {
                message = "Gemini API key is not configured."
            });
        }

        var count = Math.Clamp(request.Count, 3, 20);

        List<GeneratedCard> generated;

        try
        {
            generated = await GenerateWithGemini(
                subject,
                topic,
                count,
                apiKey,
                model,
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Never log the API key.
            _logger.LogError(
                ex,
                "Gemini flashcard generation failed. Model: {Model}",
                model);

            return StatusCode(502, new
            {
                message = "Gemini generation failed.",
                detail = ex.Message
            });
        }

        var entities = generated
            .Where(x =>
                !string.IsNullOrWhiteSpace(x.Question) &&
                !string.IsNullOrWhiteSpace(x.Answer))
            .Take(count)
            .Select(x => new Flashcard
            {
                StudentId = studentId,
                Subject = subject,
                Topic = topic,
                Front = x.Question.Trim(),
                Back = x.Answer.Trim(),
                CreatedAt = DateTime.UtcNow
            })
            .ToList();

        if (entities.Count == 0)
        {
            return StatusCode(502, new
            {
                message = "Gemini returned no usable flashcards."
            });
        }

        try
        {
            _context.Flashcards.AddRange(entities);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save generated flashcards.");

            return StatusCode(500, new
            {
                message = "Flashcards were generated but could not be saved."
            });
        }

        var savedCards = entities.Select(x => new
        {
            id = x.Id,
            subject = x.Subject,
            topic = x.Topic,
            front = x.Front,
            back = x.Back,
            createdAt = x.CreatedAt
        }).ToList();

        return Ok(new
        {
            message = "Gemini flashcards generated and saved.",
            count = savedCards.Count,
            flashcards = savedCards
        });
    }

    private async Task<List<GeneratedCard>> GenerateWithGemini(
        string subject,
        string topic,
        int count,
        string apiKey,
        string model,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(90);

        var url =
            "https://generativelanguage.googleapis.com/v1beta/models/" +
            $"{Uri.EscapeDataString(model)}:generateContent";

        _logger.LogInformation(
            "Calling Gemini API. Model: {Model}; Endpoint: {Endpoint}",
            model,
            url);

        var prompt = $$"""
            You are an educational flashcard generator.

            Create exactly {{count}} flashcards for:
            Subject: {{subject}}
            Topic: {{topic}}

            Rules:
            - Questions must be clear and useful for revision.
            - Answers must be accurate and easy to understand.
            - Match the learner's likely school or college level.
            - Return valid JSON only, without Markdown.
            - Return exactly {{count}} flashcards.

            Required format:
            {
              "flashcards": [
                {
                  "question": "Question text",
                  "answer": "Answer text"
                }
              ]
            }
            """;

        using var httpRequest =
            new HttpRequestMessage(HttpMethod.Post, url);

        httpRequest.Headers.Add("x-goog-api-key", apiKey);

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

        using var response = await client.SendAsync(
            httpRequest,
            cancellationToken);

        var responseBody = await response.Content.ReadAsStringAsync(
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var safeErrorBody = responseBody.Length > 1500
                ? responseBody[..1500]
                : responseBody;

            _logger.LogError(
                "Gemini returned HTTP {StatusCode} for model {Model}. Response: {Response}",
                (int)response.StatusCode,
                model,
                safeErrorBody);

            throw new InvalidOperationException(
                $"Gemini returned HTTP {(int)response.StatusCode}. " +
                $"Model: {model}. Response: {safeErrorBody}");
        }

        using var document = JsonDocument.Parse(responseBody);

        if (!document.RootElement.TryGetProperty(
                "candidates", out var candidates) ||
            candidates.ValueKind != JsonValueKind.Array ||
            candidates.GetArrayLength() == 0)
        {
            throw new InvalidOperationException(
                "Gemini returned no candidates. Check the API response and model.");
        }

        var candidate = candidates[0];

        if (!candidate.TryGetProperty("content", out var content) ||
            !content.TryGetProperty("parts", out var parts) ||
            parts.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException(
                "Gemini response did not contain content parts.");
        }

        var generatedText = string.Concat(
            parts.EnumerateArray()
                .Where(p => p.TryGetProperty("text", out _))
                .Select(p => p.GetProperty("text").GetString() ?? ""));

        if (string.IsNullOrWhiteSpace(generatedText))
        {
            throw new InvalidOperationException(
                "Gemini returned an empty response.");
        }

        using var generatedJson = JsonDocument.Parse(generatedText);

        if (!generatedJson.RootElement.TryGetProperty(
                "flashcards", out var flashcards) ||
            flashcards.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException(
                "Gemini response did not contain a flashcards array.");
        }

        var result = new List<GeneratedCard>();

        foreach (var item in flashcards.EnumerateArray())
        {
            var question =
                item.TryGetProperty("question", out var q) &&
                q.ValueKind == JsonValueKind.String
                    ? q.GetString()
                    : null;

            var answer =
                item.TryGetProperty("answer", out var a) &&
                a.ValueKind == JsonValueKind.String
                    ? a.GetString()
                    : null;

            if (!string.IsNullOrWhiteSpace(question) &&
                !string.IsNullOrWhiteSpace(answer))
            {
                result.Add(new GeneratedCard(question, answer));
            }
        }

        if (result.Count == 0)
        {
            throw new InvalidOperationException(
                "Gemini returned no valid question-and-answer pairs.");
        }

        return result;
    }
}

public sealed class GenerateFlashcardsRequest
{
    public string Subject { get; set; } = "";
    public string Topic { get; set; } = "";
    public int Count { get; set; } = 10;
}

public sealed record GeneratedCard(
    string Question,
    string Answer);
