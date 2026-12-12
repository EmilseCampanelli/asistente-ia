using Asistente.Api.Datos;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Asistente.Tests;

/// <summary>Postgres real en Docker, con las migraciones aplicadas. Se comparte entre las pruebas de la colección.</summary>
public class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _contenedor = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public string ConnectionString => _contenedor.GetConnectionString();

    public AppDbContext CrearContexto() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        // Los hosts completos de las pruebas no deben correr los recordatorios de service (T-07 los prueba aparte).
        Environment.SetEnvironmentVariable("Tareas__Recordatorios__Activa", "false");
        await _contenedor.StartAsync();
        await using var db = CrearContexto();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _contenedor.DisposeAsync();
}

[CollectionDefinition("postgres")]
public class PostgresCollection : ICollectionFixture<PostgresFixture>;
