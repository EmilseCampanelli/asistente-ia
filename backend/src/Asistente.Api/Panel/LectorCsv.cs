using System.Globalization;
using System.Text;

namespace Asistente.Api.Panel;

/// <summary>
/// Lector de CSV simple (sin librerías): separador coma o punto y coma (el que más aparezca en la primera línea;
/// Excel en Argentina usa punto y coma), comillas dobles con "" como comilla escapada, saltos de línea dentro de comillas
/// y BOM. Ignora las líneas vacías.
/// </summary>
public static class LectorCsv
{
    public static List<List<string>> Leer(string texto)
    {
        texto = texto.TrimStart('﻿');
        var separador = ElegirSeparador(texto);
        var filas = new List<List<string>>();
        var fila = new List<string>();
        var celda = new StringBuilder();
        var entreComillas = false;
        var huboComillas = false;

        void CerrarCelda()
        {
            fila.Add(celda.ToString().Trim());
            celda.Clear();
            huboComillas = false;
        }

        void CerrarFila()
        {
            CerrarCelda();
            if (fila.Any(c => c.Length > 0)) filas.Add(fila);
            fila = [];
        }

        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreComillas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"') { celda.Append('"'); i++; }
                else if (c == '"') entreComillas = false;
                else celda.Append(c);
            }
            else if (c == '"' && celda.Length == 0 && !huboComillas) { entreComillas = true; huboComillas = true; }
            else if (c == separador) CerrarCelda();
            else if (c == '\r') { if (i + 1 < texto.Length && texto[i + 1] == '\n') i++; CerrarFila(); }
            else if (c == '\n') CerrarFila();
            else celda.Append(c);
        }
        if (celda.Length > 0 || fila.Count > 0) CerrarFila();
        return filas;
    }

    /// <summary>Nombre de columna comparable: minúsculas, sin acentos, espacios como guion bajo.</summary>
    public static string NormalizarEncabezado(string texto)
    {
        var sinAcentos = new StringBuilder();
        foreach (var c in texto.Trim().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sinAcentos.Append(c);
        return sinAcentos.ToString().ToLowerInvariant().Replace(' ', '_');
    }

    private static char ElegirSeparador(string texto)
    {
        var fin = texto.IndexOfAny(['\r', '\n']);
        var primera = fin < 0 ? texto : texto[..fin];
        return primera.Count(c => c == ';') > primera.Count(c => c == ',') ? ';' : ',';
    }
}
