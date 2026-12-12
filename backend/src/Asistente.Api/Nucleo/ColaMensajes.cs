using System.Threading.Channels;

namespace Asistente.Api.Nucleo;

/// <summary>Cola en memoria con los ids de mensajes entrantes por procesar. La consume el worker (N-06).</summary>
public class ColaMensajes
{
    private readonly Channel<Guid> _canal = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public ChannelReader<Guid> Lector => _canal.Reader;

    public void Encolar(Guid mensajeId) => _canal.Writer.TryWrite(mensajeId);
}
