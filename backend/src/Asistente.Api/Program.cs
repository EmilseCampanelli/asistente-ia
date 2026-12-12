using Asistente.Api.Panel;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.Webhook;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Configuración: appsettings.json, user-secrets (desarrollo) y variables de entorno
// (por ejemplo ConnectionStrings__Db, WhatsApp__Modo). Las variables de entorno ganan.

builder.Services.AddDbContext<AppDbContext>((sp, opciones) =>
    opciones.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Db")));
builder.Services.AddSingleton<ColaMensajes>();
builder.Services.AddScoped<IRouterMensajes, RouterMensajes>();
builder.Services.Configure<OpcionesIA>(builder.Configuration.GetSection(OpcionesIA.Seccion));
// El IChatClient se crea recién al conversar: sin IA:ApiKey la app arranca y falla solo ahí, con error claro.
builder.Services.AddSingleton<IChatClient>(sp => FabricaChatClient.Crear(sp.GetRequiredService<IOptions<OpcionesIA>>().Value));
builder.Services.AddScoped<IConversadorIA, ConversadorIA>();
builder.Services.AddScoped<Asistente.Api.Padel.ToolsPadel>();
builder.Services.AddScoped<IVerticalIA, Asistente.Api.Padel.VerticalPadel>();
builder.Services.AddScoped<Asistente.Api.Taller.ToolsTaller>();
builder.Services.AddScoped<IVerticalIA, Asistente.Api.Taller.VerticalTaller>();
builder.Services.AddScoped<IAlertasStaff, AlertasStaff>();
builder.Services.AddScoped<Asistente.Api.Padel.TurnosLiberados>();
builder.Services.AddScoped<Asistente.Api.Padel.Jugadores>();
builder.Services.AddScoped<IManejadorBotones, Asistente.Api.Padel.BotonesPadel>();
builder.Services.AddScoped<IManejadorBotones, Asistente.Api.Taller.BotonesTaller>();
// Login del panel: JWT de Supabase Auth. El negocio sale de staff.usuario_id (UsuarioActualMiddleware).
builder.Services.AgregarAutenticacionSupabase(builder.Configuration);
builder.Services.AddScoped<Asistente.Api.Panel.INegocioActual, Asistente.Api.Panel.NegocioActualJwt>();
builder.Services.AddScoped<Asistente.Api.Panel.PedidosTurno>();
builder.Services.AddScoped<Asistente.Api.Panel.Conversaciones>();
builder.Services.AddScoped<Asistente.Api.Panel.Inicio>();
builder.Services.AddScoped<Asistente.Api.Panel.MiNegocio>();
builder.Services.AddScoped<Asistente.Api.Panel.ContactosPanel>();
builder.Services.AddScoped<Asistente.Api.Taller.Vehiculos>();
builder.Services.AddScoped<Asistente.Api.Taller.Diagnosticos>();
// CORS: solo el origen del panel.
var origenPanel = (builder.Configuration["Panel:Url"] ?? "http://localhost:5173").TrimEnd('/');
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origenPanel).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddScoped<DerivadorAHumano>();
builder.Services.AddHostedService<ProcesadorMensajes>();
builder.Services.AddHostedService<Asistente.Api.Tareas.VencerTurnosLiberados>();
// Se puede apagar con Tareas__Recordatorios__Activa=false (las pruebas con el host completo lo apagan para no mandar avisos).
if (!string.Equals(builder.Configuration["Tareas:Recordatorios:Activa"], "false", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHostedService<Asistente.Api.Tareas.RecordatoriosService>();

builder.Services.Configure<OpcionesWhatsApp>(builder.Configuration.GetSection(OpcionesWhatsApp.Seccion));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<ClienteWhatsApp>(http => http.BaseAddress = new Uri("https://graph.facebook.com/"));

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseMiddleware<Asistente.Api.Panel.UsuarioActualMiddleware>();
app.UseAuthorization();

app.MapGet("/salud", () => Results.Ok(new { estado = "ok" }));

app.MapWebhookWhatsApp();
Asistente.Api.Panel.EndpointsPanel.MapEndpointsPanel(app);
Asistente.Api.Padel.EndpointsPadel.MapEndpointsPadel(app);
Asistente.Api.Taller.EndpointsTaller.MapEndpointsTaller(app);

app.Run();

// Necesario para que las pruebas puedan usar WebApplicationFactory<Program>.
public partial class Program;
