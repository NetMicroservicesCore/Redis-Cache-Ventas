using Microsoft.EntityFrameworkCore;
using PosCaja.Domain;

namespace PosCaja.Infrastructure.SqlServer;

/// <summary>Contexto EF Core para la tabla existente; su construcción no crea ni migra el esquema.</summary>
public sealed class PosCajaDbContext(DbContextOptions<PosCajaDbContext> options) : DbContext(options)
{
    public DbSet<Venta> Ventas => Set<Venta>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfiguration(new VentaConfiguration());
}
