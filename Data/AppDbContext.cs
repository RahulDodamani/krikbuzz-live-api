using KrikbuzzLive.Models;
using Microsoft.EntityFrameworkCore;
namespace KrikbuzzLive.Data
{
    public class AppDbContext(DbContextOptions<AppDbContext> options): DbContext(options)
    {
        public DbSet<User> Users => Set<User>();
        public DbSet<Match> Matches => Set<Match>();
        public DbSet<Ball> Balls => Set<Ball>();
        public DbSet<Prediction> Predictions => Set<Prediction>();
        public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>()
                .Property(u => u.Email)
                .HasMaxLength(256);

            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            modelBuilder.Entity<Match>()
                .Property(m => m.Id)
                .HasMaxLength(64);

            modelBuilder.Entity<Ball>()
                .Property(b => b.MatchId)
                .HasMaxLength(64);

            modelBuilder.Entity<Ball>()
                .HasIndex(b => new { b.MatchId, b.Seq })
                .IsUnique();

            modelBuilder.Entity<Prediction>()
                .Property(p => p.MatchId)
                .HasMaxLength(64);

            modelBuilder.Entity<Prediction>()
                .HasIndex(p => new { p.MatchId, p.UserId, p.Innings, p.Over })
                .IsUnique();

            modelBuilder.Entity<ChatMessage>()
                .Property(c => c.MatchId)
                .HasMaxLength(64);
        }

    }
}
