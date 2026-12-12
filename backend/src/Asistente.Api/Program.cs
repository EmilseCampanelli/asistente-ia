using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.Webhook;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Configuración: appsettings.json, user-secrets (desarrollo) y variables de entorno
// (por ejemplo ConnectionStrings__Db, WhatsApp__Modo). Las variables de entorno ganan.

builder.Services.AddDbContext<AppDbContext>((sp, opciones) =>
    opciones.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Db")));
builder.Services.AddSingleton<ColaMensajes>();
builder.Services.AddScoped<IRouterMensajes, RouterMensajes>();
builder.Services.AddScoped<IConversadorIA, ConversadorPendiente>(); // N-08
builder.Services.AddScoped<IAlertasStaff, AlertasStaffPendiente>(); // N-09
builder.Services.AddHostedService<ProcesadorMensajes>();

builder.Services.Configure<OpcionesWhatsApp>(builder.Configuration.GetSection(OpcionesWhatsApp.Seccion));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<ClienteWhatsApp>(http => http.BaseAddress = new Uri("https://graph.facebook.com/"));

var app = builder.Build();

app.MapGet("/salud", () => Results.Ok(new { estado = "ok" }));

app.MapWebhookWhatsApp();

app.Run();

// Necesario para que las pruebas puedan usar WebApplicationFactory<Program>.
public partial class Program;
