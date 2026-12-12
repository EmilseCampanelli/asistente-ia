using Asistente.Api.Datos;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Configuración: appsettings.json, user-secrets (desarrollo) y variables de entorno
// (por ejemplo ConnectionStrings__Db, WhatsApp__Modo). Las variables de entorno ganan.

builder.Services.AddDbContext<AppDbContext>(opciones =>
    opciones.UseNpgsql(builder.Configuration.GetConnectionString("Db")));

var app = builder.Build();

app.MapGet("/salud", () => Results.Ok(new { estado = "ok" }));

app.Run();

// Necesario para que las pruebas puedan usar WebApplicationFactory<Program>.
public partial class Program;
