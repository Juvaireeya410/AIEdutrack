
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LectureController : ControllerBase
{
    private readonly AppDbContext _context;

    public LectureController(AppDbContext context)
    {
        _context = context;
    }

    // Add a new lecture
    [HttpPost]
    public async Task<IActionResult> AddLecture(
        [FromBody] LectureRequest request)
    {
        if (request.TeacherId <= 0)
        {
            return BadRequest(new
            {
                message = "A valid teacher ID is required."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Title) ||
            string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.Topic))
        {
            return BadRequest(new
            {
                message = "Title, subject and topic are required."
            });
        }

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == request.TeacherId);

        if (teacher == null)
        {
            return NotFound(new
            {
                message = "Teacher not found."
            });
        }

        var lecture = new Lecture
        {
            TeacherId = request.TeacherId,
            Title = request.Title.Trim(),
            Subject = request.Subject.Trim(),
            Topic = request.Topic.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _context.Lectures.Add(lecture);
        await _context.SaveChangesAsync();

        return Created(
            $"/api/Lecture/teacher/{lecture.TeacherId}",
            new
            {
                message = "Lecture added successfully.",
                lecture = new
                {
                    id = lecture.Id,
                    teacherId = lecture.TeacherId,
                    title = lecture.Title,
                    subject = lecture.Subject,
                    topic = lecture.Topic,
                    createdAt = lecture.CreatedAt
                }
            });
    }

    // Get all lectures belonging to a teacher
    [HttpGet("teacher/{teacherId:int}")]
    public async Task<IActionResult> GetTeacherLectures(int teacherId)
    {
        if (teacherId <= 0)
        {
            return BadRequest(new
            {
                message = "A valid teacher ID is required."
            });
        }

        var lectures = await _context.Lectures
            .AsNoTracking()
            .Where(l => l.TeacherId == teacherId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync();

        return Ok(lectures);
    }

    // Delete a lecture by its ID
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteLecture(int id)
    {
        if (id <= 0)
        {
            return BadRequest(new
            {
                message = "A valid lecture ID is required."
            });
        }

        var lecture = await _context.Lectures
            .FirstOrDefaultAsync(l => l.Id == id);

        if (lecture == null)
        {
            return NotFound(new
            {
                message = "Lecture not found."
            });
        }

        _context.Lectures.Remove(lecture);
        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Lecture deleted successfully.",
            deletedLectureId = id
        });
    }
}

public class LectureRequest
{
    public int TeacherId { get; set; }

    public string Title { get; set; } = "";

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";
}
