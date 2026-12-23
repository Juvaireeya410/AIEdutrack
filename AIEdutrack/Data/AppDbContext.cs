using AIEdutrack.Models;
using Microsoft.EntityFrameworkCore;

namespace AIEdutrack.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Student> Students => Set<Student>();

    public DbSet<Teacher> Teachers => Set<Teacher>();

    public DbSet<Test> Tests => Set<Test>();

    public DbSet<Question> Questions => Set<Question>();

    public DbSet<TestAttempt> TestAttempts => Set<TestAttempt>();

    public DbSet<StudentProgress> StudentProgress => Set<StudentProgress>();

    public DbSet<Lecture> Lectures => Set<Lecture>();

    public DbSet<Flashcard> Flashcards => Set<Flashcard>();
    public DbSet<LiveQuizSession> LiveQuizSessions => Set<LiveQuizSession>();

    public DbSet<Classroom> Classrooms => Set<Classroom>();
    public DbSet<ClassroomStudent> ClassroomStudents
    => Set<ClassroomStudent>();

    public DbSet<ClassroomMaterial> ClassroomMaterials
    => Set<ClassroomMaterial>();

    public DbSet<ClassroomAssignment> ClassroomAssignments
        => Set<ClassroomAssignment>();

    public DbSet<AssignmentSubmission> AssignmentSubmissions
        => Set<AssignmentSubmission>();

    public DbSet<ClassroomAnnouncement>
    ClassroomAnnouncements => Set<ClassroomAnnouncement>();
    public DbSet<StudyTask> StudyTasks => Set<StudyTask>();
    public DbSet<Notification> Notifications => Set<Notification>();

}