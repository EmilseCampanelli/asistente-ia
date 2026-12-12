using Asistente.Api.Nucleo;

namespace Asistente.Api.Padel;

// Entidades de pádel. El SQL de referencia está en specs/002-padel/plan.md.

public class Preferencia
{
    public Guid Id { get; set; }
    public Guid ContactoId { get; set; }
    public short DiaSemana { get; set; }                    // 0 = domingo
    public TimeOnly HoraDesde { get; set; }
    public TimeOnly HoraHasta { get; set; }

    public Contacto? Contacto { get; set; }
}

public class TurnoLiberado
{
    public Guid Id { get; set; }
    public long Numero { get; set; }
    public Guid NegocioId { get; set; }
    public string Cancha { get; set; } = "";
    public DateOnly Fecha { get; set; }
    public TimeOnly Hora { get; set; }
    public string Estado { get; set; } = "borrador";        // borrador | ofrecido | tomado | vencido | cancelado
    public Guid? TomadoPor { get; set; }
    public Guid? CreadoPor { get; set; }
    public DateTime VenceEn { get; set; }
    public DateTime CreadoEn { get; set; }

    public Negocio? Negocio { get; set; }
    public Contacto? Tomador { get; set; }
}

public class Oferta
{
    public Guid TurnoLiberadoId { get; set; }
    public Guid ContactoId { get; set; }
    public DateTime EnviadoEn { get; set; }

    public TurnoLiberado? TurnoLiberado { get; set; }
    public Contacto? Contacto { get; set; }
}
