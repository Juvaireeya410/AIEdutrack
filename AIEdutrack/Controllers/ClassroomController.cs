
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ClassroomController : ControllerBase
{
    private readonly AppDbContext _context;

    public ClassroomController(AppDbContext context)
    {
        _context = context;
    }

    // CREATE CLASSROOM
    [HttpPost]
    public async Task<IActionResult> CreateClassroom(
        [FromBody] CreateClassroomRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.Subject))
        {
            return BadRequest(new
            {
                message = "Classroom name and subject are required."
            });
        }

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == request.TeacherId);

        if (teacher == null)
        {
            return NotFound(new { message = "Teacher not found." });
        }

        string classCode;

        do
        {
            classCode = Convert.ToHexString(
                RandomNumberGenerator.GetBytes(3));
        }
        while (await _context.Classrooms
            .AnyAsync(c => c.ClassCode == classCode));

        var classroom = new Classroom
        {
            Name = request.Name.Trim(),
            Subject = request.Subject.Trim(),
            TeacherId = request.TeacherId,
            ClassCode = classCode,
            CreatedAt = DateTime.UtcNow
        };

        _context.Classrooms.Add(classroom);
        await _context.SaveChangesAsync();

        return CreatedAtAction(
            nameof(GetClassroom),
            new { id = classroom.Id },
            new
            {
                message = "Classroom created successfully!",
                classroom = new
                {
                    classroom.Id,
                    classroom.Name,
                    classroom.Subject,
                    classroom.TeacherId,
                    classroom.ClassCode,
                    classroom.CreatedAt
                }
            });
    }

    // GET CLASSROOM BY ID
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetClassroom(int id)
    {
        var classroom = await _context.Classrooms
            .Include(c => c.Teacher)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (classroom == null)
        {
            return NotFound(new { message = "Classroom not found." });
        }

        return Ok(new
        {
            classroom.Id,
            classroom.Name,
            classroom.Subject,
            classroom.TeacherId,
            TeacherName = classroom.Teacher?.Name,
            classroom.ClassCode,
            classroom.CreatedAt
        });
    }

    // GET ALL CLASSROOMS OF A TEACHER
    [HttpGet("teacher/{teacherId:int}")]
    public async Task<IActionResult> GetTeacherClassrooms(int teacherId)
    {
        var teacherExists = await _context.Teachers
            .AnyAsync(t => t.Id == teacherId);

        if (!teacherExists)
        {
            return NotFound(new { message = "Teacher not found." });
        }

        var classrooms = await _context.Classrooms
            .Where(c => c.TeacherId == teacherId)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Subject,
                c.TeacherId,
                c.ClassCode,
                c.CreatedAt
            })
            .ToListAsync();

        return Ok(classrooms);
    }

    // STUDENT JOINS CLASSROOM USING CLASS CODE
    [HttpPost("join")]
    public async Task<IActionResult> JoinClassroom(
        [FromBody] JoinClassroomRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ClassCode))
        {
            return BadRequest(new
            {
                message = "Class code is required."
            });
        }

        if (request.StudentId <= 0)
        {
            return BadRequest(new
            {
                message = "A valid StudentId is required."
            });
        }

        var code = request.ClassCode.Trim().ToUpperInvariant();

        var classroom = await _context.Classrooms
            .FirstOrDefaultAsync(c => c.ClassCode == code);

        if (classroom == null)
        {
            return NotFound(new
            {
                message = "Invalid classroom code."
            });
        }

        var studentExists = await _context.Students
            .AnyAsync(s => s.Id == request.StudentId);

        if (!studentExists)
        {
            return NotFound(new
            {
                message = "Student not found."
            });
        }

        var alreadyJoined = await _context.ClassroomStudents
            .AnyAsync(cs =>
                cs.ClassroomId == classroom.Id &&
                cs.StudentId == request.StudentId);

        if (alreadyJoined)
        {
            return Conflict(new
            {
                message = "Student has already joined this classroom."
            });
        }

        var membership = new ClassroomStudent
        {
            ClassroomId = classroom.Id,
            StudentId = request.StudentId,
            JoinedAt = DateTime.UtcNow
        };

        _context.ClassroomStudents.Add(membership);
        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Joined classroom successfully.",
            classroom.Id,
            classroom.Name,
            classroom.Subject,
            classroom.ClassCode,
            membership.StudentId,
            membership.JoinedAt
        });
    }

    // GET CLASSROOMS JOINED BY A STUDENT
    [HttpGet("student/{studentId:int}")]
    public async Task<IActionResult> GetStudentClassrooms(int studentId)
    {
        var studentExists = await _context.Students
            .AnyAsync(s => s.Id == studentId);

        if (!studentExists)
        {
            return NotFound(new { message = "Student not found." });
        }

        var classrooms = await _context.ClassroomStudents
            .Where(cs => cs.StudentId == studentId)
            .Select(cs => new
            {
                cs.Classroom!.Id,
                cs.Classroom.Name,
                cs.Classroom.Subject,
                cs.Classroom.ClassCode,
                cs.JoinedAt
            })
            .ToListAsync();

        return Ok(classrooms);
    }
}

// CREATE CLASSROOM REQUEST
public class CreateClassroomRequest
{
    [Required]
    [StringLength(100)]
    public string Name { get; set; } = "";

    [Required]
    [StringLength(100)]
    public string Subject { get; set; } = "";

    [Range(1, int.MaxValue)]
    public int TeacherId { get; set; }
}

// JOIN CLASSROOM REQUEST
public class JoinClassroomRequest
{
    [Range(1, int.MaxValue)]
    public int StudentId { get; set; }

    [Required]
    [StringLength(10)]
    public string ClassCode { get; set; } = "";
}
