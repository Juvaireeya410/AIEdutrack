using AIEdutrack.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class QuestionController : ControllerBase
{
    private readonly AppDbContext _context;

    public QuestionController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet("test/{testId}")]
    public async Task<IActionResult> GetQuestions(int testId)
    {
        var test = await _context.Tests
            .FirstOrDefaultAsync(t => t.Id == testId);

        if (test == null)
        {
            return NotFound(new
            {
                message = "Test not found."
            });
        }

        var questions = await _context.Questions
            .Where(q => q.TestId == testId)
            .OrderBy(q => q.Id)
            .Select(q => new
            {
                id = q.Id,
                questionText = q.QuestionText,
                optionA = q.OptionA,
                optionB = q.OptionB,
                optionC = q.OptionC,
                optionD = q.OptionD
            })
            .ToListAsync();

        return Ok(new
        {
            test = new
            {
                id = test.Id,
                subject = test.Subject,
                topic = test.Topic,
                difficulty = test.Difficulty,
                questionCount = test.QuestionCount
            },
            questions = questions
        });
    }
}