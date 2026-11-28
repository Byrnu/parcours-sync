using Microsoft.EntityFrameworkCore;
using ParcoursSync.Core.Domain;

namespace ParcoursSync.Core.Storage;

/// <summary>Schéma commun du magasin SQLite et SQL Server.</summary>
public sealed class SyncDbContext(DbContextOptions<SyncDbContext> options) : DbContext(options)
{
    /// <summary>Définitions de projets.</summary>
    internal DbSet<ProjectEntity> Projects => Set<ProjectEntity>();
    /// <summary>Exécutions et réservations actives.</summary>
    internal DbSet<RunEntity> Runs => Set<RunEntity>();
    /// <summary>Historique des traitements de sets.</summary>
    internal DbSet<SetRunEntity> SetRuns => Set<SetRunEntity>();
    /// <summary>Dernières empreintes et états connus par clé.</summary>
    internal DbSet<RowStateEntity> RowStates => Set<RowStateEntity>();
    /// <summary>Mutations et réponses historiques de ligne.</summary>
    internal DbSet<RowChangeEntity> RowChanges => Set<RowChangeEntity>();
    /// <summary>Événements consultables du journal.</summary>
    internal DbSet<LogEntryEntity> LogEntries => Set<LogEntryEntity>();
    /// <summary>Paramètres persistants de l’instance.</summary>
    internal DbSet<SettingEntity> Settings => Set<SettingEntity>();

    /// <summary>Définit le schéma partagé, les clés, les index et les relations des deux fournisseurs.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<ProjectEntity>(project =>
        {
            project.ToTable("Projects");
            project.HasKey(item => item.Id);
            project.Property(item => item.Name).HasMaxLength(200);
            project.Property(item => item.NameKey).HasMaxLength(200);
            project.HasIndex(item => item.NameKey).IsUnique();
        });

        modelBuilder.Entity<RunEntity>(run =>
        {
            run.ToTable("Runs");
            run.HasKey(item => item.Id);
            run.Property(item => item.Trigger).HasConversion<string>().HasMaxLength(16);
            run.Property(item => item.Status).HasConversion<string>().HasMaxLength(16);
            run.Property(item => item.Host).HasMaxLength(255);
            run.Property(item => item.Version).HasMaxLength(64);
            run.HasIndex(item => item.StartedTicks);
            run.HasIndex(item => item.ProjectId).IsUnique().HasFilter("EndedTicks IS NULL");
            run.HasOne<ProjectEntity>().WithMany().HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SetRunEntity>(setRun =>
        {
            setRun.ToTable("SetRuns");
            setRun.HasKey(item => item.Id);
            setRun.Property(item => item.Status).HasConversion<string>().HasMaxLength(16);
            setRun.HasIndex(item => new { item.RunId, item.Position }).IsUnique();
            setRun.HasOne<RunEntity>().WithMany().HasForeignKey(item => item.RunId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RowStateEntity>(row =>
        {
            row.ToTable("RowStates");
            row.HasKey(item => new { item.ProjectId, item.SetId, item.KeyHash });
            row.Property(item => item.KeyHash).HasMaxLength(64).IsUnicode(false);
            row.Property(item => item.RowHash).HasMaxLength(64).IsUnicode(false);
            row.Property(item => item.ShapeHash).HasMaxLength(64).IsUnicode(false);
            row.HasIndex(item => new { item.ProjectId, item.SetId, item.LastSeenRunId });
            row.HasOne<ProjectEntity>().WithMany().HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RowChangeEntity>(change =>
        {
            change.ToTable("RowChanges");
            change.HasKey(item => item.Id);
            change.Property(item => item.Kind).HasConversion<string>().HasMaxLength(16);
            change.HasIndex(item => new { item.SetRunId, item.Kind });
            change.HasOne<SetRunEntity>().WithMany().HasForeignKey(item => item.SetRunId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LogEntryEntity>(log =>
        {
            log.ToTable("LogEntries");
            log.HasKey(item => item.Id);
            log.Property(item => item.Level).HasMaxLength(16);
            log.HasOne<RunEntity>().WithMany().HasForeignKey(item => item.RunId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SettingEntity>(setting =>
        {
            setting.ToTable("Settings");
            setting.HasKey(item => item.Key);
            setting.Property(item => item.Key).HasMaxLength(100);
        });
    }
}
