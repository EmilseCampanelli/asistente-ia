<#
Manda un mensaje simulado de un cliente al webhook local, con id nuevo y firma X-Hub-Signature-256.
Es la forma cómoda de tener una conversación completa; los ejemplos fijos están en simular-webhook.http.

Ejemplos:
  ./scripts/simular-mensaje.ps1 -Texto "Hola, ¿tienen cancha para mañana?"
  ./scripts/simular-mensaje.ps1 -Tipo imagen -Texto "Así quedó el paragolpes"
  ./scripts/simular-mensaje.ps1 -Tipo boton -BotonId "tomar:123" -BotonTitulo "Tomar"

La API tiene que correr con WhatsApp__Modo=simulado y WhatsApp__AppSecret igual al secreto de acá
(por defecto el de prueba inventado "secreto-de-prueba-inventado"; no uses uno real).
#>
param(
    [ValidateSet("texto", "imagen", "boton")][string]$Tipo = "texto",
    [string]$Texto = "Hola",
    [string]$BotonId = "tomar:123",
    [string]$BotonTitulo = "Tomar",
    [string]$Telefono = "5491100008001",          # cliente de prueba inventado
    [string]$PhoneNumberId = "100000000000001",   # Club de Prueba (semilla N-03); Taller de Prueba: 100000000000002
    [string]$Url = "http://localhost:5000/webhooks/whatsapp",
    [string]$Secreto = $(if ($env:WhatsApp__AppSecret) { $env:WhatsApp__AppSecret } else { "secreto-de-prueba-inventado" })
)

$waId = "wamid.SIM" + [guid]::NewGuid().ToString("N")
$mensaje = [ordered]@{ from = $Telefono; id = $waId; timestamp = [string][DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }
switch ($Tipo) {
    "texto" { $mensaje.type = "text"; $mensaje.text = @{ body = $Texto } }
    "imagen" { $mensaje.type = "image"; $mensaje.image = @{ id = "media-" + [guid]::NewGuid().ToString("N"); mime_type = "image/jpeg"; caption = $Texto } }
    "boton" { $mensaje.type = "interactive"; $mensaje.interactive = @{ type = "button_reply"; button_reply = @{ id = $BotonId; title = $BotonTitulo } } }
}

$cuerpo = [ordered]@{
    object = "whatsapp_business_account"
    entry  = @(@{
        id      = "1"
        changes = @(@{
            field = "messages"
            value = [ordered]@{
                messaging_product = "whatsapp"
                metadata          = @{ display_phone_number = "5491100000000"; phone_number_id = $PhoneNumberId }
                contacts          = @(@{ profile = @{ name = "Cliente Prueba" }; wa_id = $Telefono })
                messages          = @($mensaje)
            }
        })
    })
} | ConvertTo-Json -Depth 10 -Compress

$bytes = [Text.Encoding]::UTF8.GetBytes($cuerpo)
$hmac = [Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($Secreto))
$firma = "sha256=" + ([BitConverter]::ToString($hmac.ComputeHash($bytes)) -replace "-", "").ToLowerInvariant()

# Se manda con archivo temporal en bytes exactos: la firma es sobre el cuerpo crudo.
$tmp = New-TemporaryFile
try {
    [IO.File]::WriteAllBytes($tmp, $bytes)
    $codigo = curl.exe -s -o NUL -w "%{http_code}" -X POST $Url `
        -H "Content-Type: application/json" -H "X-Hub-Signature-256: $firma" --data-binary "@$tmp"
    Write-Host "HTTP $codigo - tipo=$Tipo id=$waId"
} finally { Remove-Item $tmp -ErrorAction SilentlyContinue }
