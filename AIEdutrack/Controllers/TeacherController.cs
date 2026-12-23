
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TeacherController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly PasswordHasher<Teacher> _passwordHasher;
    private readonly IConfiguration _configuration;

    public TeacherController(
        AppDbContext context,
        IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
        _passwordHasher = new PasswordHasher<Teacher>();
    }

    // REGISTER
    [HttpPost("register")]
    public IActionResult Register([FromBody] TeacherRegisterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new
            {
                message = "Name, email and password are required."
            });
        }

        var email = request.Email.Trim();

        var existingTeacher = _context.Teachers
            .FirstOrDefault(t => t.Email == email);

        if (existingTeacher != null)
        {
            return BadRequest(new
            {
                message = "Email already registered."
            });
        }

        var teacher = new Teacher
        {
            Name = request.Name.Trim(),
            Email = email,
            CreatedAt = DateTime.UtcNow
        };

        teacher.PasswordHash = _passwordHasher.HashPassword(
            teacher,
            request.Password
        );

        _context.Teachers.Add(teacher);
        _context.SaveChanges();

        return Ok(new
        {
            message = "Teacher registered successfully.",
            teacherId = teacher.Id,
            name = teacher.Name,
            email = teacher.Email
        });
    }

    // LOGIN WITH JWT
    [HttpPost("login")]
    public IActionResult Login([FromBody] TeacherLoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrEmpty(request.Password))
        {
            return BadRequest(new
            {
                message = "Email and password are required."
            });
        }

        var email = request.Email.Trim();

        var teacher = _context.Teachers
            .FirstOrDefault(t => t.Email == email);

        if (teacher == null)
        {
            return Unauthorized(new
            {
                message = "Invalid email or password."
            });
        }

        var result = _passwordHasher.VerifyHashedPassword(
            teacher,
            teacher.PasswordHash,
            request.Password
        );

        if (result == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new
            {
                message = "Invalid email or password."
            });
        }

        var jwtKey = _configuration["Jwt:Key"];
        var issuer = _configuration["Jwt:Issuer"];
        var audience = _configuration["Jwt:Audience"];

        if (string.IsNullOrWhiteSpace(jwtKey) ||
            string.IsNullOrWhiteSpace(issuer) ||
            string.IsNullOrWhiteSpace(audience))
        {
            return StatusCode(500, new
            {
                message = "Authentication configuration is missing."
            });
        }

        if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
        {
            return StatusCode(500, new
            {
                message = "JWT signing key must be at least 32 bytes."
            });
        }

        var claims = new[]
        {
            new Claim("teacherId", teacher.Id.ToString()),
            new Claim(ClaimTypes.Name, teacher.Name),
            new Claim(ClaimTypes.Email, teacher.Email),
            new Claim("role", "Teacher")
        };

        var signingKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwtKey));

        var credentials = new SigningCredentials(
            signingKey,
            SecurityAlgorithms.HmacSha256);

        var jwt = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: credentials
        );

        var token = new JwtSecurityTokenHandler()
            .WriteToken(jwt);

        return Ok(new
        {
            message = "Login successful.",
            teacherId = teacher.Id,
            name = teacher.Name,
            email = teacher.Email,
            token = token
        });
    }

    // GET TEACHER PROFILE
    [Authorize(Roles = "Teacher")]
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        var teacherId = GetTeacherId();

        if (teacherId == null)
            return Unauthorized();

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == teacherId.Value);

        if (teacher == null)
        {
            return NotFound(new
            {
                message = "Teacher not found."
            });
        }

        return Ok(new
        {
            teacherId = teacher.Id,
            name = teacher.Name,
            email = teacher.Email
        });
    }

    // UPDATE TEACHER PROFILE
    [Authorize(Roles = "Teacher")]
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile(
        [FromBody] UpdateTeacherProfileRequest request)
    {
        var teacherId = GetTeacherId();

        if (teacherId == null)
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new
            {
                message = "Name is required."
            });
        }

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == teacherId.Value);

        if (teacher == null)
        {
            return NotFound(new
            {
                message = "Teacher not found."
            });
        }

        teacher.Name = request.Name.Trim();

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Profile updated successfully.",
            teacherId = teacher.Id,
            name = teacher.Name,
            email = teacher.Email
        });
    }

    // CHANGE PASSWORD
    [Authorize(Roles = "Teacher")]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangeTeacherPasswordRequest request)
    {
        var teacherId = GetTeacherId();

        if (teacherId == null)
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
            string.IsNullOrWhiteSpace(request.NewPassword) ||
            string.IsNullOrWhiteSpace(request.ConfirmPassword))
        {
            return BadRequest(new
            {
                message = "All password fields are required."
            });
        }

        if (request.NewPassword.Length < 8)
        {
            return BadRequest(new
            {
                message = "New password must be at least 8 characters."
            });
        }

        if (request.NewPassword != request.ConfirmPassword)
        {
            return BadRequest(new
            {
                message = "New password and confirm password do not match."
            });
        }

        var teacher = await _context.Teachers
            .FirstOrDefaultAsync(t => t.Id == teacherId.Value);

        if (teacher == null)
        {
            return NotFound(new
            {
                message = "Teacher not found."
            });
        }

        var result = _passwordHasher.VerifyHashedPassword(
            teacher,
            teacher.PasswordHash,
            request.CurrentPassword
        );

        if (result == PasswordVerificationResult.Failed)
        {
            return BadRequest(new
            {
                message = "Current password is incorrect."
            });
        }

        teacher.PasswordHash = _passwordHasher.HashPassword(
            teacher,
            request.NewPassword
        );

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Password changed successfully."
        });
    }

    // EXISTING DASHBOARD
    [HttpGet("dashboard/{teacherId}")]
    public async Task<IActionResult> Dashboard(int teacherId)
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

        var lectureCount = await _context.Lectures
            .CountAsync(l => l.TeacherId == teacherId);

        var testCount = await _context.Tests
            .CountAsync(t => t.TeacherId == teacherId);

        var submittedTestCount = await _context.TestAttempts
            .Join(
                _context.Tests,
                attempt => attempt.TestId,
                test => test.Id,
                (attempt, test) => new
                {
                    Attempt = attempt,
                    Test = test
                })
            .CountAsync(x => x.Test.TeacherId == teacherId);

        var studentScores = await _context.TestAttempts
            .Join(
                _context.Students,
                attempt => attempt.StudentId,
                student => student.Id,
                (attempt, student) => new
                {
                    Attempt = attempt,
                    Student = student
                })
            .Join(
                _context.Tests,
                x => x.Attempt.TestId,
                test => test.Id,
                (x, test) => new
                {
                    x.Attempt,
                    x.Student,
                    Test = test
                })
            .Where(x => x.Test.TeacherId == teacherId)
            .OrderByDescending(x => x.Attempt.AttemptedAt)
            .Select(x => new
            {
                studentName = x.Student.Name,
                studentEmail = x.Student.Email,
                testName = x.Test.Subject + " - " + x.Test.Topic,
                score = x.Attempt.Score,
                totalQuestions = x.Attempt.TotalQuestions,
                attemptedAt = x.Attempt.AttemptedAt
            })
            .ToListAsync();

        return Ok(new
        {
            teacher = new
            {
                id = teacher.Id,
                name = teacher.Name,
                email = teacher.Email
            },

            statistics = new
            {
                lectureCount = lectureCount,
                testCount = testCount,
                submittedTestCount = submittedTestCount
            },

            studentScores = studentScores
        });
    }

    // GET LOGGED-IN TEACHER ID FROM TOKEN
    private int? GetTeacherId()
    {
        var id = User.FindFirst("teacherId")?.Value;

        if (int.TryParse(id, out var teacherId))
            return teacherId;

        return null;
    }
}

// REQUEST MODELS
public class TeacherRegisterRequest
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class TeacherLoginRequest
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class UpdateTeacherProfileRequest
{
    public string Name { get; set; } = "";
}

public class ChangeTeacherPasswordRequest
{
    public string CurrentPassword { get; set; } = "";
    public string NewPassword { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
}
