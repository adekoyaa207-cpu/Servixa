using Microsoft.EntityFrameworkCore;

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
    }

}