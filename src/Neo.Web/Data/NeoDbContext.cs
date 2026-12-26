using Microsoft.EntityFrameworkCore;

namespace Neo.Web.Data;

public class NeoDbContext(DbContextOptions<NeoDbContext> options) : DbContext(options)
{
    public DbSet<PlanDay> PlanDays => Set<PlanDay>();
    public DbSet<PlanItem> PlanItems => Set<PlanItem>();
    public DbSet<FoodPortion> FoodPortions => Set<FoodPortion>();
    public DbSet<WorkoutStep> WorkoutSteps => Set<WorkoutStep>();
    public DbSet<ItemReport> ItemReports => Set<ItemReport>();
    public DbSet<WaterLog> WaterLogs => Set<WaterLog>();
    public DbSet<WatchWorkout> WatchWorkouts => Set<WatchWorkout>();
    public DbSet<HealthSample> HealthSamples => Set<HealthSample>();
    public DbSet<AppSettings> Settings => Set<AppSettings>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(9, 2);
        b.Properties<string>().HaveMaxLength(400);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<PlanDay>(e =>
        {
            e.HasIndex(x => x.Date).IsUnique();
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.HasMany(x => x.Items).WithOne(x => x.PlanDay!).HasForeignKey(x => x.PlanDayId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.WaterLogs).WithOne().HasForeignKey(x => x.PlanDayId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<PlanItem>(e =>
        {
            e.Property(x => x.Instructions).HasMaxLength(4000);
            e.HasMany(x => x.Foods).WithOne().HasForeignKey(x => x.PlanItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Steps).WithOne().HasForeignKey(x => x.PlanItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Report).WithOne(x => x.PlanItem!).HasForeignKey<ItemReport>(x => x.PlanItemId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<WorkoutStep>().Property(x => x.Instructions).HasMaxLength(2000);
        m.Entity<ItemReport>(e =>
        {
            e.Property(x => x.Notes).HasMaxLength(4000);
            e.Property(x => x.StepLog).HasMaxLength(8000);
            e.HasOne(x => x.WatchWorkout).WithMany().HasForeignKey(x => x.WatchWorkoutId).OnDelete(DeleteBehavior.SetNull);
        });
        m.Entity<WatchWorkout>(e =>
        {
            e.HasIndex(x => x.StartUtc);
            e.HasIndex(x => x.ExternalId);
        });
        m.Entity<PushDevice>(e =>
        {
            e.Property(x => x.Endpoint).HasMaxLength(800);   // resta sotto il limite di 1700 byte degli indici SQL Server
            e.HasIndex(x => x.Endpoint).IsUnique();
        });
        m.Entity<PlanItem>().HasIndex(x => x.NotifiedAtUtc);
        m.Entity<PlanItem>().Property(x => x.Tag).HasMaxLength(40);
        m.Entity<AppSettings>().Property(x => x.LastRecalcJson).HasMaxLength(8000);
        m.Entity<HealthSample>(e =>
        {
            e.HasIndex(x => new { x.Metric, x.StartUtc });
            e.Property(x => x.Value).HasPrecision(12, 3);
        });
    }
}
