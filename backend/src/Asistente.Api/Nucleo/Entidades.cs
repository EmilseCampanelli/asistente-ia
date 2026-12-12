namespace Asistente.Api.Nucleo;

// Entidades del modelo del núcleo. El SQL de referencia está en specs/001-nucleo/plan.md.
// Las columnas jsonb se guardan como texto JSON; quien las usa las (de)serializa.

public class Negocio
{
    public Guid Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Tipo { get; set; } = "";                 // padel | taller
    public string WaPhoneNumberId { get; set; } = "";
    public string ZonaHoraria { get; set; } = "America/Argentina/Buenos_Aires";
    public string Info { get; set; } = "{}";
    public string Config { get; set; } = "{}";
    public bool Activo { get; set; } = true;
    public DateTime CreadoEn { get; set; }

    public List<Staff> Staff { get; set; } = [];
}

public class Staff
{
    public Guid Id { get; set; }
    public Guid NegocioId { get; set; }
    public string Nombre { get; set; } = "";
    public string? Telefono { get; set; }
    public Guid? UsuarioId { get; set; }
    public string Rol { get; set; } = "staff";              // dueno | staff
    public bool RecibeAlertas { get; set; } = true;

    public Negocio? Negocio { get; set; }
}

public class Contacto
{
    public Guid Id { get; set; }
    public Guid NegocioId { get; set; }
    public string Telefono { get; set; } = "";
    public string? Nombre { get; set; }
    public bool AceptaAvisos { get; set; }
    public DateTime? AceptaAvisosEn { get; set; }
    public DateTime? BajaEn { get; set; }
    public DateTime? PausadoHasta { get; set; }
    public DateTime? UltimaAlertaEn { get; set; }
    public DateTime CreadoEn { get; set; }

    public Negocio? Negocio { get; set; }
}

public class Mensaje
{
    public Guid Id { get; set; }
    public Guid NegocioId { get; set; }
    public string Telefono { get; set; } = "";
    public string Rol { get; set; } = "";                   // cliente | staff | bot | persona
    public string? WaMessageId { get; set; }
    public string Tipo { get; set; } = "";                  // texto, imagen, boton, plantilla
    public string Contenido { get; set; } = "{}";
    public DateTime? ProcesadoEn { get; set; }
    public string? Error { get; set; }
    public DateTime CreadoEn { get; set; }

    public Negocio? Negocio { get; set; }
}

public class Solicitud
{
    public Guid Id { get; set; }
    public long Numero { get; set; }
    public Guid NegocioId { get; set; }
    public Guid ContactoId { get; set; }
    public DateOnly? Fecha { get; set; }
    public TimeOnly? Hora { get; set; }
    public string Detalle { get; set; } = "{}";
    public string Estado { get; set; } = "pendiente";       // pendiente | confirmada | rechazada | cancelada
    public string? RespuestaStaff { get; set; }
    public Guid? ResueltaPor { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? ResueltoEn { get; set; }

    public Negocio? Negocio { get; set; }
    public Contacto? Contacto { get; set; }
}

public class UsoIa
{
    public Guid Id { get; set; }
    public Guid NegocioId { get; set; }
    public string Proveedor { get; set; } = "";
    public string Modelo { get; set; } = "";
    public int TokensEntrada { get; set; }
    public int TokensSalida { get; set; }
    public DateTime CreadoEn { get; set; }

    public Negocio? Negocio { get; set; }
}
