
namespace AIEdutrack.Models;

public class TestAttempt
{
    public int Id { get; set; }

    public int StudentId { get; set; }

    public int TestId { get; set; }

    // Student's current score
    public int Score { get; set; } = 0;

    public int TotalQuestions { get; set; } = 0;

    // Pending or Completed
    public string Status { get; set; } = "Pending";

    // Stores student's selected answers as JSON
    public string SavedAnswersJson { get; set; } = "{}";

    // When the student first started the test
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    // Existing timestamp retained for compatibility
    public DateTime AttemptedAt { get; set; } = DateTime.UtcNow;

    // When the student submitted the test
    public DateTime? SubmittedAt { get; set; }
}
