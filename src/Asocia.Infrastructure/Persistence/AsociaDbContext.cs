using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Persistence;

// Contexto de la base de datos. Las entidades entran en la tarea 001.
public class AsociaDbContext(DbContextOptions<AsociaDbContext> options) : DbContext(options)
{
}
