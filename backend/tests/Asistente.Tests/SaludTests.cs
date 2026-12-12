using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Asistente.Tests;

public class SaludTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _fabrica;

    public SaludTests(WebApplicationFactory<Program> fabrica) => _fabrica = fabrica;

    [Fact]
    public async Task Salud_responde_200()
    {
        var cliente = _fabrica.CreateClient();

        var respuesta = await cliente.GetAsync("/salud");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }
}
