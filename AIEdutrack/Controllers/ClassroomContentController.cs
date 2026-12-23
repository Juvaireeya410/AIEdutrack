
using AIEdutrack.Data;
using AIEdutrack.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/classroom-content")]
public class ClassroomContentController : ControllerBase
{
    private const long MaxPdfSize = 50 * 1024 * 1024;

    private readonly AppDbContext _context;
    private readonly IWebHostEnvironment _environment;

    public ClassroomContentController(
        AppDbContext context,
        IWebHostEnvironment environment)
    {
        _context = context;
        _environment = environment;
    }

    // TEACHER: UPLOAD PDF NOTES
    [HttpPost("classrooms/{classroomId:int}/notes")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadNote(
        int classroomId,
        [FromForm] PdfUploadRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return BadRequest(new { message = "Title is required." });

        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        var classroom = await _context.Classrooms
            .FirstOrDefaultAsync(c =>
                c.Id == classroomId &&
                c.TeacherId == request.TeacherId);

        if (classroom == null)
            return NotFound(new
            {
                message = "Classroom not found for this teacher."
            });

        var validation = ValidatePdf(request.File);
        if (validation != null)
            return BadRequest(new { message = validation });

        var saved = await SavePdfAsync(request.File!);

        var material = new ClassroomMaterial
        {
            ClassroomId = classroomId,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim() ?? "",
            FilePath = saved.RelativePath,
            OriginalFileName = saved.OriginalFileName,
            UploadedAt = DateTime.UtcNow
        };

        try
        {
            _context.ClassroomMaterials.Add(material);
            await _context.SaveChangesAsync();
        }
        catch
        {
            DeleteSavedFile(saved.FullPath);
            throw;
        }

        // CREATE NOTIFICATIONS FOR ENROLLED STUDENTS
        await CreateClassroomNotificationsAsync(
            classroomId,
            "New Study Material: " + material.Title,
            string.IsNullOrWhiteSpace(material.Description)
                ? "New study material has been uploaded."
                : material.Description,
            "Material",
            material.Id
        );

        return Ok(new
        {
            message = "PDF note uploaded successfully.",
            material.Id,
            material.ClassroomId,
            material.Title,
            material.Description,
            material.OriginalFileName,
            material.UploadedAt
        });
    }

    // TEACHER: CREATE ASSIGNMENT WITH PDF
    [HttpPost("classrooms/{classroomId:int}/assignments")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> CreateAssignment(
        int classroomId,
        [FromForm] PdfAssignmentRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return BadRequest(new { message = "Title is required." });

        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        var classroom = await _context.Classrooms
            .FirstOrDefaultAsync(c =>
                c.Id == classroomId &&
                c.TeacherId == request.TeacherId);

        if (classroom == null)
            return NotFound(new
            {
                message = "Classroom not found for this teacher."
            });

        if (request.DueDate.HasValue &&
            request.DueDate.Value <= DateTime.UtcNow)
        {
            return BadRequest(new
            {
                message = "DueDate must be in the future."
            });
        }

        var validation = ValidatePdf(request.File);
        if (validation != null)
            return BadRequest(new { message = validation });

        var saved = await SavePdfAsync(request.File!);

        var assignment = new ClassroomAssignment
        {
            ClassroomId = classroomId,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim() ?? "",
            FilePath = saved.RelativePath,
            OriginalFileName = saved.OriginalFileName,
            DueDate = request.DueDate,
            CreatedAt = DateTime.UtcNow
        };

        try
        {
            _context.ClassroomAssignments.Add(assignment);
            await _context.SaveChangesAsync();
        }
        catch
        {
            DeleteSavedFile(saved.FullPath);
            throw;
        }

        // CREATE NOTIFICATIONS FOR ENROLLED STUDENTS
        await CreateClassroomNotificationsAsync(
            classroomId,
            "New Assignment: " + assignment.Title,
            string.IsNullOrWhiteSpace(assignment.Description)
                ? "A new assignment has been posted."
                : assignment.Description,
            "Assignment",
            assignment.Id
        );

        return Ok(new
        {
            message = "PDF assignment created successfully.",
            assignment.Id,
            assignment.ClassroomId,
            assignment.Title,
            assignment.Description,
            assignment.OriginalFileName,
            assignment.DueDate,
            assignment.CreatedAt
        });
    }

    // TEACHER: CREATE CLASSROOM ANNOUNCEMENT
    [HttpPost("classrooms/{classroomId:int}/announcements")]
    public async Task<IActionResult> CreateAnnouncement(
        int classroomId,
        [FromBody] CreateAnnouncementRequest request)
    {
        if (request.TeacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        if (string.IsNullOrWhiteSpace(request.Title))
            return BadRequest(new { message = "Title is required." });

        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { message = "Message is required." });

        if (request.Title.Length > 150 || request.Message.Length > 2000)
            return BadRequest(new { message = "Title or message is too long." });

        var classroom = await _context.Classrooms
            .FirstOrDefaultAsync(c =>
                c.Id == classroomId &&
                c.TeacherId == request.TeacherId);

        if (classroom == null)
            return NotFound(new { message = "Classroom not found for this teacher." });

        var announcement = new ClassroomAnnouncement
        {
            ClassroomId = classroomId,
            TeacherId = request.TeacherId,
            Title = request.Title.Trim(),
            Message = request.Message.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _context.ClassroomAnnouncements.Add(announcement);
        await _context.SaveChangesAsync();

        // Get only students enrolled in this classroom
        var studentIds = await _context.ClassroomStudents
            .Where(cs => cs.ClassroomId == classroomId)
            .Select(cs => cs.StudentId)
            .Distinct()
            .ToListAsync();

        var notifications = studentIds.Select(studentId =>
            new Notification
            {
                StudentId = studentId,
                Title = "New Announcement: " + announcement.Title,
                Message = announcement.Message.Length > 1000
                    ? announcement.Message.Substring(0, 1000)
                    : announcement.Message,
                Type = "Announcement",
                RelatedId = announcement.Id,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            }).ToList();

        if (notifications.Count > 0)
        {
            _context.Notifications.AddRange(notifications);
            await _context.SaveChangesAsync();
        }

        return Ok(new
        {
            statusMessage = "Announcement posted successfully.",
            announcement.Id,
            announcement.ClassroomId,
            announcement.Title,
            announcement.Message,
            announcement.CreatedAt,
            notificationsCreated = notifications.Count
        });
    }

    // TEACHER OR JOINED STUDENT: GET CLASSROOM ANNOUNCEMENTS
    [HttpGet("classrooms/{classroomId:int}/announcements")]
    public async Task<IActionResult> GetAnnouncements(
        int classroomId,
        [FromQuery] int studentId = 0,
        [FromQuery] int teacherId = 0)
    {
        var allowed = await CanAccessClassroomAsync(
            classroomId, studentId, teacherId);

        if (!allowed)
            return Forbid();

        var announcements = await _context.ClassroomAnnouncements
            .Where(a => a.ClassroomId == classroomId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.Id,
                a.ClassroomId,
                a.Title,
                a.Message,
                a.CreatedAt
            })
            .ToListAsync();

        return Ok(announcements);
    }

    // TEACHER OR JOINED STUDENT: LIST CLASSROOM NOTES
    [HttpGet("classrooms/{classroomId:int}/notes")]
    public async Task<IActionResult> GetNotes(
        int classroomId,
        [FromQuery] int studentId = 0,
        [FromQuery] int teacherId = 0)
    {
        var allowed = await CanAccessClassroomAsync(
            classroomId, studentId, teacherId);

        if (!allowed)
            return Forbid();

        var notes = await _context.ClassroomMaterials
            .Where(m => m.ClassroomId == classroomId)
            .OrderByDescending(m => m.UploadedAt)
            .Select(m => new
            {
                m.Id,
                m.ClassroomId,
                m.Title,
                m.Description,
                m.OriginalFileName,
                m.UploadedAt
            })
            .ToListAsync();

        return Ok(notes);
    }

    // TEACHER OR JOINED STUDENT: LIST ASSIGNMENTS
    [HttpGet("classrooms/{classroomId:int}/assignments")]
    public async Task<IActionResult> GetAssignments(
        int classroomId,
        [FromQuery] int studentId = 0,
        [FromQuery] int teacherId = 0)
    {
        var allowed = await CanAccessClassroomAsync(
            classroomId, studentId, teacherId);

        if (!allowed)
            return Forbid();

        var assignments = await _context.ClassroomAssignments
            .Where(a => a.ClassroomId == classroomId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.Id,
                a.ClassroomId,
                a.Title,
                a.Description,
                a.OriginalFileName,
                a.DueDate,
                a.CreatedAt
            })
            .ToListAsync();

        return Ok(assignments);
    }

    // TEACHER OR JOINED STUDENT: DOWNLOAD NOTE PDF
    [HttpGet("notes/{id:int}/download")]
    public async Task<IActionResult> DownloadNote(
        int id,
        [FromQuery] int studentId = 0,
        [FromQuery] int teacherId = 0)
    {
        var material = await _context.ClassroomMaterials
            .FirstOrDefaultAsync(m => m.Id == id);

        if (material == null)
            return NotFound(new { message = "Note not found." });

        var allowed = await CanAccessClassroomAsync(
            material.ClassroomId, studentId, teacherId);

        if (!allowed)
            return Forbid();

        return DownloadPdf(material.FilePath, material.OriginalFileName);
    }

    // TEACHER OR JOINED STUDENT: DOWNLOAD ASSIGNMENT PDF
    [HttpGet("assignments/{id:int}/download")]
    public async Task<IActionResult> DownloadAssignment(
        int id,
        [FromQuery] int studentId = 0,
        [FromQuery] int teacherId = 0)
    {
        var assignment = await _context.ClassroomAssignments
            .FirstOrDefaultAsync(a => a.Id == id);

        if (assignment == null)
            return NotFound(new { message = "Assignment not found." });

        var allowed = await CanAccessClassroomAsync(
            assignment.ClassroomId, studentId, teacherId);

        if (!allowed)
            return Forbid();

        return DownloadPdf(
            assignment.FilePath, assignment.OriginalFileName);
    }

    // STUDENT: SUBMIT PDF FOR AN ASSIGNMENT
    [HttpPost("assignments/{assignmentId:int}/submissions")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> SubmitAssignment(
        int assignmentId,
        [FromForm] PdfSubmissionRequest request)
    {
        if (request.StudentId <= 0)
            return BadRequest(new { message = "Valid StudentId is required." });

        var assignment = await _context.ClassroomAssignments
            .FirstOrDefaultAsync(a => a.Id == assignmentId);

        if (assignment == null)
            return NotFound(new { message = "Assignment not found." });

        var isMember = await _context.ClassroomStudents
            .AnyAsync(cs =>
                cs.ClassroomId == assignment.ClassroomId &&
                cs.StudentId == request.StudentId);

        if (!isMember)
            return Forbid();

        if (assignment.DueDate.HasValue &&
            assignment.DueDate.Value < DateTime.UtcNow)
        {
            return BadRequest(new
            {
                message = "The assignment deadline has passed."
            });
        }

        var validation = ValidatePdf(request.File);
        if (validation != null)
            return BadRequest(new { message = validation });

        var existing = await _context.AssignmentSubmissions
            .FirstOrDefaultAsync(s =>
                s.AssignmentId == assignmentId &&
                s.StudentId == request.StudentId);

        var saved = await SavePdfAsync(request.File!);

        if (existing == null)
        {
            existing = new AssignmentSubmission
            {
                AssignmentId = assignmentId,
                StudentId = request.StudentId,
                FilePath = saved.RelativePath,
                OriginalFileName = saved.OriginalFileName,
                SubmittedAt = DateTime.UtcNow
            };

            _context.AssignmentSubmissions.Add(existing);
        }
        else
        {
            var oldPath = GetFullPath(existing.FilePath);

            existing.FilePath = saved.RelativePath;
            existing.OriginalFileName = saved.OriginalFileName;
            existing.SubmittedAt = DateTime.UtcNow;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch
            {
                DeleteSavedFile(saved.FullPath);
                throw;
            }

            DeleteSavedFile(oldPath);

            return Ok(new
            {
                message = "Submission updated successfully.",
                existing.Id,
                existing.AssignmentId,
                existing.StudentId,
                existing.OriginalFileName,
                existing.SubmittedAt
            });
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch
        {
            DeleteSavedFile(saved.FullPath);
            throw;
        }

        return Ok(new
        {
            message = "Assignment submitted successfully.",
            existing.Id,
            existing.AssignmentId,
            existing.StudentId,
            existing.OriginalFileName,
            existing.SubmittedAt
        });
    }

    // TEACHER: LIST SUBMISSIONS FOR AN ASSIGNMENT
    [HttpGet("assignments/{assignmentId:int}/submissions")]
    public async Task<IActionResult> GetSubmissions(
        int assignmentId,
        [FromQuery] int teacherId)
    {
        var assignment = await _context.ClassroomAssignments
            .FirstOrDefaultAsync(a => a.Id == assignmentId);

        if (assignment == null)
            return NotFound(new { message = "Assignment not found." });

        var ownsClassroom = await _context.Classrooms
            .AnyAsync(c =>
                c.Id == assignment.ClassroomId &&
                c.TeacherId == teacherId);

        if (!ownsClassroom)
            return Forbid();

        var submissions = await _context.AssignmentSubmissions
            .Where(s => s.AssignmentId == assignmentId)
            .OrderByDescending(s => s.SubmittedAt)
            .Select(s => new
            {
                s.Id,
                s.StudentId,
                s.OriginalFileName,
                s.SubmittedAt
            })
            .ToListAsync();

        return Ok(submissions);
    }

    // TEACHER: DOWNLOAD A STUDENT SUBMISSION
    [HttpGet("submissions/{submissionId:int}/download")]
    public async Task<IActionResult> DownloadSubmission(
        int submissionId,
        [FromQuery] int teacherId)
    {
        var submission = await _context.AssignmentSubmissions
            .Include(s => s.Assignment)
            .FirstOrDefaultAsync(s => s.Id == submissionId);

        if (submission == null)
            return NotFound(new { message = "Submission not found." });

        var classroomId = submission.Assignment!.ClassroomId;

        var ownsClassroom = await _context.Classrooms
            .AnyAsync(c =>
                c.Id == classroomId &&
                c.TeacherId == teacherId);

        if (!ownsClassroom)
            return Forbid();

        return DownloadPdf(
            submission.FilePath, submission.OriginalFileName);
    }

    // TEACHER: DELETE A NOTE AND ITS PDF FILE
    [HttpDelete("notes/{id:int}")]
    public async Task<IActionResult> DeleteNote(
        int id,
        [FromQuery] int teacherId)
    {
        if (teacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        var material = await _context.ClassroomMaterials
            .FirstOrDefaultAsync(m => m.Id == id);

        if (material == null)
            return NotFound(new { message = "Note not found." });

        var ownsClassroom = await _context.Classrooms.AnyAsync(c =>
            c.Id == material.ClassroomId && c.TeacherId == teacherId);

        if (!ownsClassroom)
            return Forbid();

        var fullPath = GetFullPath(material.FilePath);
        _context.ClassroomMaterials.Remove(material);
        await _context.SaveChangesAsync();
        DeleteSavedFile(fullPath);

        return Ok(new { message = "Note deleted successfully." });
    }

    // TEACHER: DELETE AN ASSIGNMENT, ITS SUBMISSIONS, AND ASSOCIATED PDF FILES
    [HttpDelete("assignments/{id:int}")]
    public async Task<IActionResult> DeleteAssignment(
        int id,
        [FromQuery] int teacherId)
    {
        if (teacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        var assignment = await _context.ClassroomAssignments
            .FirstOrDefaultAsync(a => a.Id == id);

        if (assignment == null)
            return NotFound(new { message = "Assignment not found." });

        var ownsClassroom = await _context.Classrooms.AnyAsync(c =>
            c.Id == assignment.ClassroomId && c.TeacherId == teacherId);

        if (!ownsClassroom)
            return Forbid();

        var submissions = await _context.AssignmentSubmissions
            .Where(s => s.AssignmentId == id)
            .ToListAsync();

        var filesToDelete = submissions
            .Select(s => GetFullPath(s.FilePath))
            .Append(GetFullPath(assignment.FilePath))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _context.AssignmentSubmissions.RemoveRange(submissions);
        _context.ClassroomAssignments.Remove(assignment);
        await _context.SaveChangesAsync();

        foreach (var filePath in filesToDelete)
            DeleteSavedFile(filePath);

        return Ok(new { message = "Assignment and its submissions deleted successfully." });
    }

    // TEACHER: DELETE AN ANNOUNCEMENT
    [HttpDelete("announcements/{id:int}")]
    public async Task<IActionResult> DeleteAnnouncement(
        int id,
        [FromQuery] int teacherId)
    {
        if (teacherId <= 0)
            return BadRequest(new { message = "Valid TeacherId is required." });

        var announcement = await _context.ClassroomAnnouncements
            .FirstOrDefaultAsync(a => a.Id == id);

        if (announcement == null)
            return NotFound(new { message = "Announcement not found." });

        var ownsClassroom = await _context.Classrooms.AnyAsync(c =>
            c.Id == announcement.ClassroomId && c.TeacherId == teacherId);

        if (!ownsClassroom)
            return Forbid();

        _context.ClassroomAnnouncements.Remove(announcement);
        await _context.SaveChangesAsync();

        return Ok(new { message = "Announcement deleted successfully." });
    }

    // CREATE NOTIFICATIONS FOR ONLY ENROLLED CLASSROOM STUDENTS
    private async Task CreateClassroomNotificationsAsync(
        int classroomId,
        string title,
        string message,
        string type,
        int relatedId)
    {
        var studentIds = await _context.ClassroomStudents
            .Where(cs => cs.ClassroomId == classroomId)
            .Select(cs => cs.StudentId)
            .Distinct()
            .ToListAsync();

        if (studentIds.Count == 0)
            return;

        var notifications = studentIds.Select(studentId =>
            new Notification
            {
                StudentId = studentId,
                Title = title.Length > 150
                    ? title.Substring(0, 150)
                    : title,
                Message = message.Length > 1000
                    ? message.Substring(0, 1000)
                    : message,
                Type = type,
                RelatedId = relatedId,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            }).ToList();

        _context.Notifications.AddRange(notifications);
        await _context.SaveChangesAsync();
    }

    private async Task<bool> CanAccessClassroomAsync(
        int classroomId, int studentId, int teacherId)
    {
        if (teacherId > 0 &&
            await _context.Classrooms.AnyAsync(c =>
                c.Id == classroomId && c.TeacherId == teacherId))
        {
            return true;
        }

        if (studentId > 0 &&
            await _context.ClassroomStudents.AnyAsync(cs =>
                cs.ClassroomId == classroomId &&
                cs.StudentId == studentId))
        {
            return true;
        }

        return false;
    }

    private static string? ValidatePdf(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return "Please select a PDF file.";

        if (file.Length > MaxPdfSize)
            return "PDF file must be 50 MB or smaller.";

        if (!string.Equals(
            Path.GetExtension(file.FileName),
            ".pdf",
            StringComparison.OrdinalIgnoreCase))
        {
            return "Only PDF files are allowed.";
        }

        return null;
    }

    private async Task<SavedPdf> SavePdfAsync(IFormFile file)
    {
        var uploadsRoot = Path.Combine(
            _environment.ContentRootPath,
            "App_Data",
            "ClassroomUploads");

        Directory.CreateDirectory(uploadsRoot);

        var storedName = $"{Guid.NewGuid():N}.pdf";
        var fullPath = Path.Combine(uploadsRoot, storedName);

        await using (var input = file.OpenReadStream())
        {
            var header = new byte[5];
            var bytesRead = await input.ReadAsync(header.AsMemory(0, 5));

            if (bytesRead != 5 ||
                header[0] != 0x25 ||
                header[1] != 0x50 ||
                header[2] != 0x44 ||
                header[3] != 0x46 ||
                header[4] != 0x2D)
            {
                throw new InvalidDataException(
                    "The uploaded file is not a valid PDF.");
            }

            input.Position = 0;

            await using var output = new FileStream(
                fullPath, FileMode.CreateNew, FileAccess.Write);

            await input.CopyToAsync(output);
        }

        return new SavedPdf(
            Path.Combine("App_Data", "ClassroomUploads", storedName),
            fullPath,
            Path.GetFileName(file.FileName));
    }

    private IActionResult DownloadPdf(string relativePath, string fileName)
    {
        var fullPath = GetFullPath(relativePath);

        if (!System.IO.File.Exists(fullPath))
            return NotFound(new { message = "PDF file not found on server." });

        return PhysicalFile(
            fullPath,
            "application/pdf",
            Path.GetFileName(fileName));
    }

    private string GetFullPath(string relativePath)
    {
        var root = Path.GetFullPath(Path.Combine(
            _environment.ContentRootPath,
            "App_Data",
            "ClassroomUploads"));

        var fileName = Path.GetFileName(relativePath);

        return Path.Combine(root, fileName);
    }

    private static void DeleteSavedFile(string path)
    {
        try
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
        catch
        {
            // Log cleanup failures in production.
        }
    }

    private sealed record SavedPdf(
        string RelativePath,
        string FullPath,
        string OriginalFileName);
}

public class PdfUploadRequest
{
    public int TeacherId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public IFormFile? File { get; set; }
}

public class PdfAssignmentRequest
{
    public int TeacherId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DateTime? DueDate { get; set; }
    public IFormFile? File { get; set; }
}

public class PdfSubmissionRequest
{
    public int StudentId { get; set; }
    public IFormFile? File { get; set; }
}

public class CreateAnnouncementRequest
{
    public int TeacherId { get; set; }
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
}
