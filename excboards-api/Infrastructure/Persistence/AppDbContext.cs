using Domain.Entities;
using Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserBoard> UserBoards => Set<UserBoard>();
    public DbSet<UserProject> UserProjects => Set<UserProject>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<BoardCollaborator> BoardCollaborators => Set<BoardCollaborator>();
    public DbSet<BoardThumbnail> BoardThumbnails => Set<BoardThumbnail>();
    public DbSet<WorldBoard> WorldBoards => Set<WorldBoard>();
    public DbSet<BoardLike> BoardLikes => Set<BoardLike>();
    public DbSet<BoardBookmark>  BoardBookmarks => Set<BoardBookmark>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();
    public DbSet<UserFollow> UserFollows => Set<UserFollow>();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // trigram matching for board search (ILIKE '%term%' on Name/Description)
        builder.HasPostgresExtension("pg_trgm");

        builder.Entity<User>(u =>
        {
            u.Property(x => x.BanReason).HasMaxLength(500);
            u.HasIndex(x => x.UserName).HasMethod("gin").HasOperators("gin_trgm_ops")
                .HasDatabaseName("IX_AspNetUsers_UserName_trgm");
            u.HasIndex(x => new { x.UserName, x.Id });
        });

        builder.Entity<AdminAuditLog>(a =>
        {
            a.Property(x => x.Action).HasConversion<string>().HasMaxLength(64);
            a.Property(x => x.TargetType).HasConversion<string>().HasMaxLength(32);
            a.Property(x => x.Reason).HasMaxLength(500);
            a.Property(x => x.Details).HasColumnType("jsonb");
            a.HasIndex(x => x.CreatedAt);
            a.HasIndex(x => x.TargetId);
            a.HasIndex(x => x.AdminId);
        });

        builder.Entity<BoardBookmark>(bm =>
        {
            bm.HasIndex(x => new {  x.UserId, x.BoardId}).IsUnique();
            bm.HasOne(x => x.Board)
                .WithMany(b => b.BoardBookmarks)
                .HasForeignKey(x => x.BoardId);
        });
        
        builder.Entity<BoardLike>(l =>
        {
            l.HasIndex(x => new { x.UserId, x.BoardId }).IsUnique();
            l.HasOne(x => x.Board)
                .WithMany(b => b.BoardLikes)
                .HasForeignKey(x => x.BoardId);
        });

        builder.Entity<UserFollow>(f =>
        {
            f.HasIndex(x => new { x.FollowerId, x.FolloweeId }).IsUnique();
            
            f.HasIndex(x => new { x.FolloweeId, x.CreatedAt });
            f.ToTable(t => t.HasCheckConstraint("CK_UserFollows_NoSelfFollow", "\"FollowerId\" <> \"FolloweeId\""));

            f.HasOne<User>()
                .WithMany()
                .HasForeignKey(x => x.FollowerId)
                .OnDelete(DeleteBehavior.Cascade);
            f.HasOne<User>()
                .WithMany()
                .HasForeignKey(x => x.FolloweeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WorldBoard>(wb =>
        {
            wb.HasIndex(x =>  x.CreatedAt).IsUnique();
            wb.HasQueryFilter(x => x.DeletedAt == null);
        });

        builder.Entity<RefreshToken>(rt =>
        {
            rt.HasIndex(x => x.TokenHash).IsUnique();
            rt.HasIndex(x => new { x.UserId, x.SessionId });
            rt.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UserBoard>(b =>
        {
            b.HasMany(x => x.Tags)
                .WithMany();

            b.HasOne<User>()
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasIndex(x => x.UserId);
            b.HasIndex(x => new { x.IsPublished, x.Updated });
            b.HasIndex(x => new { x.Created, x.Id }).HasFilter("\"DeletedAt\" IS NULL");
            b.HasIndex(x => new { x.UserId, x.PublishedAt });
            b.HasIndex(x => new { x.UserId, x.NormalizedName }).IsUnique();
            b.HasIndex(x => x.Name).HasMethod("gin").HasOperators("gin_trgm_ops");
            b.HasIndex(x => x.Description).HasMethod("gin").HasOperators("gin_trgm_ops");

            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Description).HasMaxLength(1000);
            
            b.HasQueryFilter(x => x.DeletedAt == null);
        });

        builder.Entity<BoardThumbnail>(p =>
        {
            p.HasIndex(x => new { x.BoardId, x.Position }).IsUnique();
        });

        builder.Entity<UserProject>(p =>
        {
            p.HasMany(up => up.UserBoards)
                .WithMany();

            p.HasOne<User>()
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            p.HasIndex(x => x.UserId);

            p.Property(x => x.Name).HasMaxLength(200);
            p.Property(x => x.Description).HasMaxLength(1000);
        });

        builder.Entity<Tag>(t =>
        {
            t.HasIndex(x => x.Name).IsUnique();
            t.Property(x => x.Name).HasMaxLength(100);
        });

        builder.Entity<BoardCollaborator>(c =>
        {
            c.HasOne(x => x.Board)
                .WithMany(b => b.Collaborators)
                .HasForeignKey(x => x.BoardId)
                .OnDelete(DeleteBehavior.Cascade);

            c.HasOne<User>()
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            c.HasIndex(x => new { x.BoardId, x.UserId }).IsUnique();
            
            c.HasQueryFilter(x => x.Board.DeletedAt == null);
        });
    }
}
