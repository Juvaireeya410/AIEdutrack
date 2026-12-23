using System.ComponentModel.DataAnnotations.Schema;

namespace AIEdutrack.Models
{
    public class ClassroomStudent
    {
        public int Id { get; set; }

        public int ClassroomId { get; set; }

        [ForeignKey(nameof(ClassroomId))]
        public Classroom? Classroom { get; set; }

        public int StudentId { get; set; }

        [ForeignKey(nameof(StudentId))]
        public Student? Student { get; set; }

        public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    }
}
