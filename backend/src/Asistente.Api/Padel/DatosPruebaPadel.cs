namespace Asistente.Api.Padel;

/// <summary>Datos de prueba inventados del club: info, config y 10 jugadores con preferencias.</summary>
public static class DatosPruebaPadel
{
    public const string InfoClub = """
        {"direccion":"Av. Siempreviva 742","horario":{"lun-vie":"08:00-24:00","sab-dom":"09:00-23:00"},"duracion_turno_min":90,"canchas":["Cancha 1","Cancha 2","Cancha 3","Cancha 4"],"precios":[{"franja":"lun-vie hasta 17","precio":28000},{"franja":"pico","precio":40000}],"clases":"Clases grupales martes y jueves 19 h. Consultar por particulares.","otros":"Alquiler de paletas $3.000. Vestuarios con ducha."}
        """;

    public const string ConfigClub = """
        {"max_avisos_por_turno":20,"max_avisos_por_dia_por_jugador":1,"vence_min_antes":60}
        """;

    public static readonly DateTime FechaConsentimiento = new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);

    public static Guid IdJugador(int n) => Guid.Parse($"11111111-1111-1111-bbbb-{n:D12}");

    public static string TelefonoJugador(int n) => $"54911000100{n:D2}";

    private static readonly string[] Nombres =
        ["Jugador Uno", "Jugador Dos", "Jugador Tres", "Jugador Cuatro", "Jugador Cinco",
         "Jugador Seis", "Jugador Siete", "Jugador Ocho", "Jugador Nueve", "Jugador Diez"];

    // (jugador, día de la semana 0 = domingo, desde, hasta)
    public static readonly (int Jugador, short Dia, string Desde, string Hasta)[] Franjas =
    [
        (1, 1, "19:00", "22:00"), (1, 3, "19:00", "22:00"),
        (2, 1, "18:00", "21:00"), (2, 5, "20:00", "23:00"),
        (3, 2, "19:00", "23:00"),
        (4, 2, "08:00", "11:00"), (4, 4, "08:00", "11:00"),
        (5, 3, "20:00", "23:00"), (5, 1, "19:00", "21:00"),
        (6, 6, "10:00", "14:00"), (6, 0, "10:00", "14:00"),
        (7, 4, "19:00", "22:00"),
        (8, 5, "18:00", "22:00"), (8, 6, "16:00", "20:00"),
        (9, 0, "17:00", "21:00"),
        (10, 3, "19:00", "21:30"), (10, 1, "20:00", "23:00"),
    ];

    public static IEnumerable<(Guid Id, string Telefono, string Nombre)> Jugadores() =>
        Enumerable.Range(1, 10).Select(n => (IdJugador(n), TelefonoJugador(n), Nombres[n - 1]));
}
