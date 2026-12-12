using Asistente.Api.Datos;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Configuración: appsettings.json, user-secrets (desarrollo) y variables de entorno
// (por ejemplo ConnectionStrings__Db, WhatsApp__Modo). Las variables de entorno ganan.

builder.Services.AddDbContext<AppDbContext>(opciones =>
    opciones.UseNpgsql(builder.Configuration.GetConnectionString("Db")));

builder.Services.Configure<OpcionesWhatsApp>(builder.Configuration.GetSection(OpcionesWhatsApp.Seccion));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<ClienteWhatsApp>(http => http.BaseAddress = new Uri("https://graph.facebook.com/"));

var app = builder.Build();

app.MapGet("/salud", () => Results.Ok(new { estado = "ok" }));

app.Run();

// Necesario para que las pruebas puedan usar WebApplicationFactory<Program>.
public partial class Program;
