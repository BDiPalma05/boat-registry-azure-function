using Microsoft.EntityFrameworkCore;

namespace Company.Function;

public class Boat
{
    public int Id { get; set; }
    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string HIN { get; set; } = string.Empty;
    public int Year { get; set; }
    public string Description { get; set; } = string.Empty;
    public double SizeFt { get; set; }
    public int HorsePower { get; set; }
    // Flags set only by validation endpoint
    public bool InvalidHIN { get; set; }
    public bool NeedsWorkDone { get; set; }
}

public class BoatDbContext : DbContext
{
    public BoatDbContext(DbContextOptions<BoatDbContext> options) : base(options) { }
    public DbSet<Boat> Boats { get; set; }
}
