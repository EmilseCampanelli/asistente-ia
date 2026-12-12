var builder = WebApplication.CreateBuilder(args);

// Configuración: appsettings.json, user-secrets (desarrollo) y variables de entorno
// (por ejemplo ConnectionStrings__Db, WhatsApp__Modo). Las variables de entorno ganan.

var app = builder.Build();

app.MapGet("/salud", () => Results.Ok(new { estado = "ok" }));

app.Run();

// Necesario para que las pruebas puedan usar WebApplicationFactory<Program>.
public partial class Program;
