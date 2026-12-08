using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Database;

public sealed class HasanaDbContext(DbContextOptions<HasanaDbContext> options) : DbContext(options);
