namespace LingvoGameOs.Db.Models
{
    public class SessionStat
    {
        public long Id { get; set; }
        public Guid SessionId { get; set; }
        public int MissionId { get; set; }
        public DateTimeOffset RecordedAt { get; set; }
        public int Points { get; set; }
        public long DeltaTime { get; set; } // Milliseconds.

        public GameSession Session { get; set; } = null!;
    }
}
