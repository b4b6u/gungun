using Gungun.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gungun.Data;

/// <summary>
/// SQLite-backed context for the workspace. Instances are short-lived: the repository creates
/// one per operation so a background refresh can never collide with a UI save.
/// </summary>
internal sealed class GungunDbContext : DbContext
{
    public GungunDbContext(DbContextOptions<GungunDbContext> options)
        : base(options)
    {
    }

    public DbSet<WorkspaceTask> Tasks => Set<WorkspaceTask>();

    public DbSet<JournalEntry> Journal { get; set; } = null!;

    public DbSet<EphemeralNote> Notes => Set<EphemeralNote>();

    public DbSet<FocusSession> FocusSessions => Set<FocusSession>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<CardLayout> CardLayouts => Set<CardLayout>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var task = modelBuilder.Entity<WorkspaceTask>();
        task.ToTable("Tasks");
        task.HasKey(t => t.Id);
        task.Property(t => t.Title).IsRequired().HasMaxLength(512);
        task.Property(t => t.IsCompleted).IsRequired();
        task.Property(t => t.CreatedAt).IsRequired();
        task.HasIndex(t => t.IsCompleted);
        task.HasIndex(t => t.Deadline);
        task.HasIndex(t => t.CreatedAt);
        task.HasIndex(t => t.CompletedAt);
        task.HasIndex(t => t.CategoryId);
        task.Property(t => t.Priority).IsRequired();
        task.HasIndex(t => t.Priority);

        var category = modelBuilder.Entity<Category>();
        category.ToTable("Categories");
        category.HasKey(c => c.Id);
        category.Property(c => c.Name).IsRequired().HasMaxLength(64);
        category.Property(c => c.Colour).IsRequired();
        category.Property(c => c.Glyph).IsRequired().HasMaxLength(8);
        category.Property(c => c.CreatedAt).IsRequired();
        category.HasIndex(c => c.CreatedAt);

        var layout = modelBuilder.Entity<CardLayout>();
        layout.ToTable("CardLayouts");
        layout.HasKey(l => l.Id);
        layout.Property(l => l.Id).IsRequired().HasMaxLength(64);
        layout.Property(l => l.Height).IsRequired();
        layout.Property(l => l.UpdatedAt).IsRequired();

        var note = modelBuilder.Entity<EphemeralNote>();
        note.ToTable("Notes");
        note.HasKey(n => n.Id);
        note.Property(n => n.Content).IsRequired();
        note.Property(n => n.LastEdited).IsRequired();

        var journal = modelBuilder.Entity<JournalEntry>();
        journal.ToTable("Journal");
        journal.HasKey(j => j.Day);
        journal.Property(j => j.Day).IsRequired().HasMaxLength(16);
        journal.Property(j => j.Text).IsRequired();

        var focus = modelBuilder.Entity<FocusSession>();
        focus.ToTable("FocusSessions");
        focus.HasKey(f => f.Id);
        focus.Property(f => f.DurationMinutes).IsRequired();
        focus.Property(f => f.CompletedAt).IsRequired();
        focus.HasIndex(f => f.CompletedAt);
    }
}
