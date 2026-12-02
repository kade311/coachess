using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Coachess.Services.Database;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CoachessDbContext>
{
    public CoachessDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<CoachessDbContext>().UseSqlServer(new CoachessSettings().ConnectionString).Options);
}
