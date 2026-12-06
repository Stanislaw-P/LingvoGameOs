using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LingvoGameOs.Db.Models
{
    public class GameSession
    {
        public Guid Id { get; set; }
        public string? UserId { get; set; }
        public Guid? GuestId { get; set; }
        public int GameId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        // Сессии, созданные до миграции, хранятся без даты игрового дня.
        public DateOnly? SessionDate { get; set; }
        public bool Used { get; set; }

        public User? User { get; set; }
    }
}
