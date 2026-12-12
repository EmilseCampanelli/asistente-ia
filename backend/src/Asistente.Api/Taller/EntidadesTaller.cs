using Asistente.Api.Nucleo;

namespace Asistente.Api.Taller;

// Entidades de taller. El SQL de referencia está en specs/003-taller/plan.md.

public class Vehiculo
{
    public Guid Id { get; set; }
    public Guid NegocioId { get; set; }
    public Guid ContactoId { get; set; }
    public string Patente { get; set; } = "";               // en mayúsculas, sin espacios
    public string? Marca { get; set; }
    public string? Modelo { get; set; }
    public short? Anio { get; set; }
    public int? Km { get; set; }
    public DateOnly? UltimoService { get; set; }
    public short IntervaloMeses { get; set; } = 6;
    public DateTime? UltimoRecordatorioEn { get; set; }

    public Negocio? Negocio { get; set; }
    public Contacto? Contacto { get; set; }
}

public class Orden
{
    public Guid Id { get; set; }
    public Guid NegocioId { get; set; }
    public Guid VehiculoId { get; set; }
    public string Estado { get; set; } = "recibido";        // recibido | en_diagnostico | esperando_repuesto | en_reparacion | listo | entregado
    public bool Abierta { get; set; } = true;
    public DateTime? AvisadoEn { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }

    public Negocio? Negocio { get; set; }
    public Vehiculo? Vehiculo { get; set; }
}

public class Diagnostico
{
    public Guid Id { get; set; }
    public Guid NegocioId { get; set; }
    public Guid ContactoId { get; set; }
    public Guid? VehiculoId { get; set; }
    public string Sintomas { get; set; } = "";
    public string CausasPosibles { get; set; } = "[]";      // jsonb, máximo 3
    public string Urgencia { get; set; } = "media";         // alta | media | baja
    public string Resumen { get; set; } = "";
    public string? CorreccionMecanico { get; set; }
    public DateTime CreadoEn { get; set; }

    public Negocio? Negocio { get; set; }
    public Contacto? Contacto { get; set; }
    public Vehiculo? Vehiculo { get; set; }
}
