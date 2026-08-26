using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Servixa.Models.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions options) : base(options) { }

    public DbSet<User> Users { get; set; }
    public DbSet<Message> Messages { get; set; }
    public DbSet<Service> Services { get; set; }
    public DbSet<Job> Jobs { get; set; }
    public DbSet<Payment> Payments { get; set; }
    public DbSet<Dispute> Disputes { get; set; }
    public DbSet<Post> Posts { get; set; }
    public DbSet<Comment> Comments { get; set; }
    public DbSet<Like> Likes { get; set; }
    public DbSet<Save> Saves { get; set; }
    public DbSet<CommentLike> CommentLikes { get; set; }
    public DbSet<Transaction> Transactions { get; set; }
    public DbSet<Rating> Ratings { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<PostTag> PostTags { get; set; }
    public DbSet<ArtisanContact> ArtisanContacts { get; set; }
    public DbSet<Appeal> Appeals { get; set; }
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Self-referencing replies
        modelBuilder.Entity<Comment>()
            .HasOne(c => c.ParentComment)
            .WithMany(c => c.Replies)
            .HasForeignKey(c => c.ParentCommentId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Message>()
    .HasOne(m => m.SharedPost)
    .WithMany()
    .HasForeignKey(m => m.SharedPostId)
    .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Message>()
    .HasOne(m => m.Job)
    .WithMany()
    .HasForeignKey(m => m.JobId)
    .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Message>()
    .HasIndex(m => new { m.SenderId, m.ReceiverId, m.CreatedAt });

        modelBuilder.Entity<Message>()
            .HasIndex(m => new { m.ReceiverId, m.SenderId, m.CreatedAt });

        modelBuilder.Entity<Message>()
            .HasIndex(m => new { m.ReceiverId, m.IsRead });

        modelBuilder.Entity<Job>()
            .HasIndex(j => new { j.ArtisanId, j.CustomerId });
        // ── Force every DateTime / DateTime? column to be treated as UTC ──
        // Prevents "Cannot write DateTime with Kind=Local" crashes forever,
        // even if a model default or a future controller ever forgets UtcNow.
        var utcConverter = new ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        var nullableUtcConverter = new ValueConverter<DateTime?, DateTime?>(
            v => v.HasValue
                ? (v.Value.Kind == DateTimeKind.Utc ? v.Value : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc))
                : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime))
                    property.SetValueConverter(utcConverter);
                else if (property.ClrType == typeof(DateTime?))
                    property.SetValueConverter(nullableUtcConverter);
            }
        }
    }

}