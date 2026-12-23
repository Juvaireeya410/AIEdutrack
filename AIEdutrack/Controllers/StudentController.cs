
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
public class StudentController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PasswordHasher<Student> _passwordHasher;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;

    public StudentController(
        AppDbContext db,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        _db = db;
        _configuration = configuration;
        _environment = environment;
        _passwordHasher = new PasswordHasher<Student>();
    }

    // REGISTER
    [HttpPost("register")]
    public IActionResult Register(
        [FromBody] StudentRegisterRequest request)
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

        var existingStudent = _db.Students
            .FirstOrDefault(s => s.Email == email);

        if (existingStudent != null)
        {
            return BadRequest(new
            {
                message = "Email already registered."
            });
        }

        var student = new Student
        {
            Name = request.Name.Trim(),
            Email = email,
            CreatedAt = DateTime.UtcNow
        };

        student.PasswordHash =
            _passwordHasher.HashPassword(
                student,
                request.Password);

        _db.Students.Add(student);
        _db.SaveChanges();

        return Ok(new
        {
            message = "Student registered successfully.",
            studentId = student.Id,
            name = student.Name,
            email = student.Email
        });
    }

    // LOGIN
    [HttpPost("login")]
    public IActionResult Login(
        [FromBody] StudentLoginRequest request)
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

        var student = _db.Students
            .FirstOrDefault(s => s.Email == email);

        if (student == null)
        {
            return Unauthorized(new
            {
                message = "Invalid email or password."
            });
        }

        var result = _passwordHasher.VerifyHashedPassword(
            student,
            student.PasswordHash,
            request.Password);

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
            new Claim(
                ClaimTypes.NameIdentifier,
                student.Id.ToString()),

            new Claim(ClaimTypes.Name, student.Name),
            new Claim(ClaimTypes.Email, student.Email),
            new Claim("role", "Student")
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
            signingCredentials: credentials);

        var token = new JwtSecurityTokenHandler()
            .WriteToken(jwt);

        return Ok(new
        {
            message = "Login successful.",
            studentId = student.Id,
            name = student.Name,
            email = student.Email,
            token = token
        });
    }

    // GET STUDENT PROFILE
    [Authorize(Roles = "Student")]
    [HttpGet("profile")]
    public IActionResult GetProfile()
    {
        var studentId = GetStudentId();

        if (studentId == null)
            return Unauthorized();

        var student = _db.Students
            .FirstOrDefault(s => s.Id == studentId.Value);

        if (student == null)
            return NotFound(new { message = "Student not found." });

        return Ok(new
        {
            studentId = student.Id,
            name = student.Name,
            email = student.Email,
            profilePicture = student.ProfilePicturePath
        });
    }

    // UPLOAD / CHANGE PROFILE PICTURE
    [Authorize(Roles = "Student")]
    [HttpPost("profile-picture")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> UploadProfilePicture(
        IFormFile file)
    {
        var studentId = GetStudentId();

        if (studentId == null)
            return Unauthorized();

        var student = await _db.Students
            .FirstOrDefaultAsync(s => s.Id == studentId.Value);

        if (student == null)
            return NotFound(new { message = "Student not found." });

        if (file == null || file.Length == 0)
        {
            return BadRequest(new
            {
                message = "Please select an image."
            });
        }

        if (file.Length > 5 * 1024 * 1024)
        {
            return BadRequest(new
            {
                message = "Image size must be 5 MB or less."
            });
        }

        var extension = Path.GetExtension(file.FileName)
            .ToLowerInvariant();

        var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };

        if (!allowedExtensions.Contains(extension))
        {
            return BadRequest(new
            {
                message = "Only JPG, PNG and WEBP images are allowed."
            });
        }

        // Verify the actual image file signature.
        await using var input = file.OpenReadStream();
        var header = new byte[12];
        var bytesRead = await input.ReadAsync(header, 0, header.Length);

        bool validImage =
            (extension == ".jpg" || extension == ".jpeg") &&
                bytesRead >= 3 &&
                header[0] == 0xFF &&
                header[1] == 0xD8 &&
                header[2] == 0xFF
            ||
            extension == ".png" &&
                bytesRead >= 8 &&
                header.Take(8).SequenceEqual(
                    new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            ||
            extension == ".webp" &&
                bytesRead >= 12 &&
                Encoding.ASCII.GetString(header, 0, 4) == "RIFF" &&
                Encoding.ASCII.GetString(header, 8, 4) == "WEBP";

        if (!validImage)
        {
            return BadRequest(new
            {
                message = "The selected file is not a valid supported image."
            });
        }

        var uploadsFolder = Path.Combine(
            _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot"),
            "uploads",
            "student-profiles");

        Directory.CreateDirectory(uploadsFolder);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var filePath = Path.Combine(uploadsFolder, fileName);

        await using (var output = new FileStream(filePath, FileMode.Create))
        {
            input.Position = 0;
            await input.CopyToAsync(output);
        }

        DeleteOldProfilePicture(student.ProfilePicturePath);

        student.ProfilePicturePath =
            $"/uploads/student-profiles/{fileName}";

        await _db.SaveChangesAsync();

        return Ok(new
        {
            message = "Profile picture updated successfully.",
            profilePicture = student.ProfilePicturePath
        });
    }

    // REMOVE PROFILE PICTURE
    [Authorize(Roles = "Student")]
    [HttpDelete("profile-picture")]
    public async Task<IActionResult> RemoveProfilePicture()
    {
        var studentId = GetStudentId();

        if (studentId == null)
            return Unauthorized();

        var student = await _db.Students
            .FirstOrDefaultAsync(s => s.Id == studentId.Value);

        if (student == null)
            return NotFound(new { message = "Student not found." });

        DeleteOldProfilePicture(student.ProfilePicturePath);

        student.ProfilePicturePath = null;

        await _db.SaveChangesAsync();

        return Ok(new
        {
            message = "Profile picture removed successfully."
        });
    }

    // CHANGE PASSWORD
    [Authorize(Roles = "Student")]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangeStudentPasswordRequest request)
    {
        var studentId = GetStudentId();

        if (studentId == null)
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

        var student = await _db.Students
            .FirstOrDefaultAsync(s => s.Id == studentId.Value);

        if (student == null)
            return NotFound(new { message = "Student not found." });

        var verification = _passwordHasher.VerifyHashedPassword(
            student,
            student.PasswordHash,
            request.CurrentPassword);

        if (verification == PasswordVerificationResult.Failed)
        {
            return BadRequest(new
            {
                message = "Current password is incorrect."
            });
        }

        student.PasswordHash = _passwordHasher.HashPassword(
            student,
            request.NewPassword);

        await _db.SaveChangesAsync();

        return Ok(new
        {
            message = "Password changed successfully. Please log in again."
        });
    }

    // GET AUTHENTICATED STUDENT ID
    private int? GetStudentId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (int.TryParse(id, out int studentId))
            return studentId;

        return null;
    }

    // DELETE OLD PICTURE SAFELY
    private void DeleteOldProfilePicture(string? picturePath)
    {
        if (string.IsNullOrWhiteSpace(picturePath))
            return;

        var fileName = Path.GetFileName(picturePath);

        if (string.IsNullOrWhiteSpace(fileName))
            return;

        var uploadsFolder = Path.Combine(
            _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot"),
            "uploads",
            "student-profiles");

        var oldFilePath = Path.Combine(uploadsFolder, fileName);

        if (System.IO.File.Exists(oldFilePath))
            System.IO.File.Delete(oldFilePath);
    }
}

// REQUEST MODELS
public class StudentRegisterRequest
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class StudentLoginRequest
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class ChangeStudentPasswordRequest
{
    public string CurrentPassword { get; set; } = "";
    public string NewPassword { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
}
