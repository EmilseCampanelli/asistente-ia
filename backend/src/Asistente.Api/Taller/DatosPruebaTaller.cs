namespace Asistente.Api.Taller;

/// <summary>Datos de prueba inventados del taller: info, config, 10 clientes y 15 vehículos.</summary>
public static class DatosPruebaTaller
{
    public const string InfoTaller = """
        {"direccion":"Calle Falsa 123","horario":{"lun-vie":"08:00-18:00","sab":"08:00-13:00"},"servicios":["Service y cambio de aceite","Frenos","Tren delantero","Alineación y balanceo","Diagnóstico con scanner"],"no_hacemos":["Chapa y pintura","Tapizados"],"marcas":["Fiat","Ford","Volkswagen","Chevrolet","Renault","Peugeot"]}
        """;

    public const string ConfigTaller = """
        {"dias_anticipacion_service":7,"dias_entre_recordatorios":30,"intervalo_service_meses_default":6}
        """;

    public static readonly DateTime FechaConsentimiento = new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);

    public static Guid IdCliente(int n) => Guid.Parse($"22222222-2222-2222-bbbb-{n:D12}");

    public static Guid IdVehiculo(int n) => Guid.Parse($"22222222-2222-2222-cccc-{n:D12}");

    public static string TelefonoCliente(int n) => $"54911000200{n:D2}";

    // (cliente, patente ficticia, marca, modelo, año, km, último service, intervalo en meses)
    // Fechas pensadas respecto de fines de 2026: vencidos, por vencer, al día y sin service registrado.
    public static readonly (int Cliente, string Patente, string Marca, string Modelo, short Anio, int Km, DateOnly? UltimoService, short Intervalo)[] Vehiculos =
    [
        (1, "ABC123", "Fiat", "Cronos", 2020, 62000, new DateOnly(2026, 5, 10), 6),
        (2, "ABC124", "Ford", "Fiesta", 2015, 118000, new DateOnly(2026, 6, 20), 6),
        (3, "ABC125", "Volkswagen", "Gol Trend", 2017, 95000, new DateOnly(2025, 11, 5), 6),
        (4, "ABC126", "Chevrolet", "Onix", 2021, 41000, new DateOnly(2026, 11, 15), 6),
        (5, "ABC127", "Renault", "Sandero", 2018, 87000, new DateOnly(2026, 6, 15), 6),
        (6, "ABC128", "Peugeot", "208", 2022, 28000, new DateOnly(2026, 10, 1), 6),
        (7, "ABC129", "Fiat", "Palio", 2012, 150000, null, 6),
        (8, "ABC130", "Ford", "Ranger", 2019, 99000, new DateOnly(2026, 4, 1), 12),
        (9, "ABC131", "Volkswagen", "Amarok", 2021, 70000, new DateOnly(2026, 12, 1), 12),
        (10, "ABC132", "Chevrolet", "Cruze", 2016, 132000, new DateOnly(2026, 6, 12), 6),
        (1, "ABC133", "Renault", "Kangoo", 2014, 140000, new DateOnly(2026, 1, 20), 6),
        (3, "ABC134", "Peugeot", "Partner", 2019, 83000, new DateOnly(2026, 7, 8), 6),
        (5, "ABC135", "Fiat", "Toro", 2022, 35000, new DateOnly(2026, 12, 10), 12),
        (7, "ABC136", "Ford", "Focus", 2013, 160000, new DateOnly(2026, 3, 3), 6),
        (10, "ABC137", "Volkswagen", "Polo", 2023, 12000, new DateOnly(2026, 9, 25), 6),
    ];

    public static IEnumerable<(Guid Id, string Telefono, string Nombre)> Clientes() =>
        Enumerable.Range(1, 10).Select(n => (IdCliente(n), TelefonoCliente(n), $"Cliente {n:D2}"));
}
