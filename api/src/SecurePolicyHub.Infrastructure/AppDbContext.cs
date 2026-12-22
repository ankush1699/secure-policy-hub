using Microsoft.EntityFrameworkCore;

namespace SecurePolicyHub.Infrastructure;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
