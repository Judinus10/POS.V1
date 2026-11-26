using Microsoft.EntityFrameworkCore;

namespace Xpos.Infrastructure;

internal sealed class PosSection
{
    public string Name { get; set; } = "";
    public string Payload { get; set; } = "";
}
internal sealed class StoreState
{
    public int Id { get; set; }
    public long Revision { get; set; }
    public bool Imported { get; set; }
}
internal sealed class PosDatabase(DbContextOptions<PosDatabase> options) : DbContext(options)
{
    internal DbSet<PosSection> Sections => Set<PosSection>();
    internal DbSet<StoreState> State => Set<StoreState>();
    protected override void OnModelCreating(ModelBuilder model) => Configure(model);
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<PosSection>(e =>
        {
            e.ToTable("pos_sections"); e.HasKey(x => x.Name);
            e.Property(x => x.Name).HasColumnType("TEXT").ValueGeneratedNever();
            e.Property(x => x.Payload).HasColumnType("TEXT").IsRequired();
        });
        model.Entity<StoreState>(e =>
        {
            e.ToTable("store_state"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnType("INTEGER").ValueGeneratedNever();
            e.Property(x => x.Revision).HasColumnType("INTEGER");
            e.Property(x => x.Imported).HasColumnType("INTEGER");
        });
    }
}
