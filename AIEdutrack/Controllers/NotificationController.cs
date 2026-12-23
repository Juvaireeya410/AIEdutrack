
using System.Security.Claims;
using AIEdutrack.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Student")]
public class NotificationController : ControllerBase
{
    private readonly AppDbContext _db;

    public NotificationController(AppDbContext db)
    {
        _db = db;
    }

    private bool TryGetStudentId(out int studentId)
    {
        studentId = 0;

        var studentIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier
        );

        return int.TryParse(studentIdClaim, out studentId);
    }

    // GET: api/Notification
    [HttpGet]
    public async Task<IActionResult> GetNotifications()
    {
        if (!TryGetStudentId(out int studentId))
            return Unauthorized();

        var notifications = await _db.Notifications
            .AsNoTracking()
            .Where(n => n.StudentId == studentId)
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new
            {
                n.Id,
                n.Title,
                n.Message,
                n.Type,
                n.RelatedId,
                n.Link,
                n.IsRead,
                n.CreatedAt
            })
            .ToListAsync();

        return Ok(notifications);
    }

    // GET: api/Notification/unread-count
    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount()
    {
        if (!TryGetStudentId(out int studentId))
            return Unauthorized();

        var count = await _db.Notifications
            .CountAsync(n =>
                n.StudentId == studentId &&
                !n.IsRead
            );

        return Ok(new { unreadCount = count });
    }

    // PUT: api/Notification/{id}/read
    [HttpPut("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id)
    {
        if (!TryGetStudentId(out int studentId))
            return Unauthorized();

        var notification = await _db.Notifications
            .FirstOrDefaultAsync(n =>
                n.Id == id &&
                n.StudentId == studentId
            );

        if (notification == null)
        {
            return NotFound(new
            {
                message = "Notification not found."
            });
        }

        notification.IsRead = true;

        await _db.SaveChangesAsync();

        return Ok(new
        {
            message = "Notification marked as read."
        });
    }

    // PUT: api/Notification/read-all
    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllAsRead()
    {
        if (!TryGetStudentId(out int studentId))
            return Unauthorized();

        var notifications = await _db.Notifications
            .Where(n =>
                n.StudentId == studentId &&
                !n.IsRead
            )
            .ToListAsync();

        foreach (var notification in notifications)
        {
            notification.IsRead = true;
        }

        await _db.SaveChangesAsync();

        return Ok(new
        {
            message = "All notifications marked as read."
        });
    }
}
