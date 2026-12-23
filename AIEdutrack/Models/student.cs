
namespace AIEdutrack.Models;

public class Student
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string Email { get; set; } = "";

    public string PasswordHash { get; set; } = "";

    public string? ProfilePicturePath { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<TestAttempt> TestAttempts { get; set; }
        = new List<TestAttempt>();
}
