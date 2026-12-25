using System.Text.RegularExpressions;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Llamada a BeginSystemScope detectada en el código fuente.
    /// Motivos contiene el/los textos literales del argumento (un ternario
    /// devuelve dos; una interpolación conserva su plantilla).
    /// </summary>
    internal sealed record SystemScopeCall(
        string Archivo,
        string Metodo,
        IReadOnlyList<string> Motivos);

    /// <summary>
    /// Scanner estático (sin Roslyn) para el test de gobernanza de system
    /// scopes. Blanquea comentarios y cadenas para que llaves/paréntesis
    /// dentro de literales no afecten el análisis estructural.
    /// </summary>
    internal static class SystemScopeCallScanner
    {
        private static readonly Regex LlamadaRegex = new(
            @"\bBeginSystemScope\s*\(",
            RegexOptions.Compiled);

        // Aperturas alternativas de un scope de sistema que no pasan por
        // BeginSystemScope: el último parámetro nombrado del constructor o
        // la conversión AsSystem(). Se evalúan sobre el texto sin comentarios
        // ni literales para evitar falsos positivos.
        private static readonly Regex AperturaAlternativaRegex = new(
            @"\besScopeSistema\s*:\s*true\b|\bAsSystem\s*\(",
            RegexOptions.Compiled);

        private static readonly Regex NuevaTenantScopeRegex = new(
            @"\bnew\s+TenantScope\s*\(",
            RegexOptions.Compiled);

        /// <summary>
        /// Detecta aperturas alternativas de scope de sistema en un fuente
        /// (named argument <c>esScopeSistema: true</c>, <c>AsSystem()</c> o el
        /// sexto argumento posicional <c>true</c> del constructor).
        /// Devuelve una descripción por coincidencia, sin número de línea para
        /// no acoplar el test a reformateos.
        /// </summary>
        public static IReadOnlyList<string> EscanearAperturasAlternativas(string fuente)
        {
            var limpio = BlanquearComentariosYCadenas(fuente);
            var detectadas = AperturaAlternativaRegex.Matches(limpio)
                .Select(m => m.Value.Trim())
                .ToList();

            foreach (Match match in NuevaTenantScopeRegex.Matches(limpio))
            {
                var inicioParentesis = match.Index + match.Length - 1;
                var finParentesis = EncontrarCierre(limpio, inicioParentesis, '(', ')');
                if (finParentesis < 0)
                    continue;

                var argumentos = limpio.Substring(
                    inicioParentesis + 1,
                    finParentesis - inicioParentesis - 1);
                var partes = DividirArgumentosDeNivelSuperior(argumentos);
                if (partes.Count >= 6
                    && partes[5].Trim().Equals("true", StringComparison.Ordinal))
                {
                    detectadas.Add("new TenantScope(..., true)");
                }
            }

            return detectadas.Distinct(StringComparer.Ordinal).ToList();
        }

        private static List<string> DividirArgumentosDeNivelSuperior(string argumentos)
        {
            var partes = new List<string>();
            var inicio = 0;
            var profundidad = 0;
            for (var i = 0; i < argumentos.Length; i++)
            {
                var c = argumentos[i];
                if (c is '(' or '[' or '{')
                    profundidad++;
                else if (c is ')' or ']' or '}')
                    profundidad--;
                else if (c == ',' && profundidad == 0)
                {
                    partes.Add(argumentos.Substring(inicio, i - inicio));
                    inicio = i + 1;
                }
            }
            partes.Add(argumentos[inicio..]);
            return partes;
        }

        public static IReadOnlyList<SystemScopeCall> Escanear(string archivo, string fuente)
        {
            var limpio = BlanquearComentariosYCadenas(fuente);
            var metodos = ObtenerMetodos(limpio);
            var llamadas = new List<SystemScopeCall>();

            foreach (Match match in LlamadaRegex.Matches(limpio))
            {
                var inicioParentesis = match.Index + match.Length - 1;
                var finParentesis = EncontrarCierre(limpio, inicioParentesis, '(', ')');
                if (finParentesis < 0)
                    continue;

                var argumento = fuente.Substring(
                    inicioParentesis + 1,
                    finParentesis - inicioParentesis - 1).Trim();
                var motivos = ExtraerMotivos(argumento);

                var metodo = metodos
                    .Where(m => m.Inicio < match.Index && match.Index < m.Fin)
                    .OrderBy(m => m.Fin - m.Inicio)
                    .Select(m => m.Nombre)
                    .FirstOrDefault() ?? "<global>";

                llamadas.Add(new SystemScopeCall(archivo, metodo, motivos));
            }

            return llamadas;
        }

        private static int EncontrarCierre(string limpio, int inicio, char abre, char cierra)
        {
            var profundidad = 0;
            for (var i = inicio; i < limpio.Length; i++)
            {
                if (limpio[i] == abre)
                    profundidad++;
                else if (limpio[i] == cierra)
                {
                    profundidad--;
                    if (profundidad == 0)
                        return i;
                }
            }
            return -1;
        }

        private sealed record MetodoSpan(string Nombre, int Inicio, int Fin);

        private static List<MetodoSpan> ObtenerMetodos(string limpio)
        {
            var pares = new List<(int Inicio, int Fin)>();
            var pila = new Stack<int>();
            for (var i = 0; i < limpio.Length; i++)
            {
                if (limpio[i] == '{')
                    pila.Push(i);
                else if (limpio[i] == '}' && pila.Count > 0)
                    pares.Add((pila.Pop(), i));
            }

            var metodos = new List<MetodoSpan>();
            foreach (var (inicio, fin) in pares)
            {
                var inicioCabecera = InicioDeCabecera(limpio, inicio);
                var cabecera = limpio.Substring(inicioCabecera, inicio - inicioCabecera).Trim();
                if (!EsCabeceraDeMetodo(cabecera))
                    continue;

                var nombre = ExtraerNombreMetodo(cabecera);
                if (nombre != null)
                    metodos.Add(new MetodoSpan(nombre, inicio, fin));
            }

            // Métodos con cuerpo de expresión: private X Metodo() => ...;
            for (var i = 0; i < limpio.Length - 1; i++)
            {
                if (limpio[i] != '=' || limpio[i + 1] != '>')
                    continue;

                var inicioCabecera = InicioDeCabecera(limpio, i);
                var cabecera = limpio.Substring(inicioCabecera, i - inicioCabecera).Trim();
                if (cabecera.Contains('=', StringComparison.Ordinal)
                    || !EsCabeceraDeMetodo(cabecera))
                    continue;

                var fin = limpio.IndexOf(';', i + 2);
                if (fin < 0)
                    continue;

                var nombre = ExtraerNombreMetodo(cabecera);
                if (nombre != null)
                    metodos.Add(new MetodoSpan(nombre, inicioCabecera, fin));
            }

            return metodos;
        }

        private static int InicioDeCabecera(string limpio, int posicion)
        {
            for (var j = posicion - 1; j >= 0; j--)
            {
                if (limpio[j] is ';' or '{' or '}')
                    return j + 1;
            }
            return 0;
        }

        private static bool EsCabeceraDeMetodo(string cabecera)
        {
            if (string.IsNullOrWhiteSpace(cabecera) || !cabecera.Contains(')'))
                return false;

            if (cabecera.Contains("=>", StringComparison.Ordinal))
                return false;

            if (Regex.IsMatch(cabecera, @"\b(new|return|delegate|class|interface|struct|record|namespace|enum)\b"))
                return false;

            var inicio = cabecera.TrimStart();
            if (Regex.IsMatch(
                    inicio,
                    @"^(if|else|for|foreach|while|switch|catch|try|finally|using|lock|do|fixed|checked|unchecked|unsafe|get|set|add|remove|init)\b"))
                return false;

            return ExtraerNombreMetodo(cabecera) != null;
        }

        private static string? ExtraerNombreMetodo(string cabecera)
        {
            var fin = cabecera.LastIndexOf(')');
            if (fin < 0)
                return null;

            var profundidad = 0;
            var abre = -1;
            for (var i = fin; i >= 0; i--)
            {
                if (cabecera[i] == ')')
                    profundidad++;
                else if (cabecera[i] == '(')
                {
                    profundidad--;
                    if (profundidad == 0)
                    {
                        abre = i;
                        break;
                    }
                }
            }

            if (abre <= 0)
                return null;

            var k = abre - 1;
            while (k >= 0 && char.IsWhiteSpace(cabecera[k]))
                k--;

            // Genéricos del método: Metodo<T>(...)
            if (k >= 0 && cabecera[k] == '>')
            {
                var nivel = 0;
                while (k >= 0)
                {
                    if (cabecera[k] == '>')
                        nivel++;
                    else if (cabecera[k] == '<')
                    {
                        nivel--;
                        if (nivel == 0)
                        {
                            k--;
                            break;
                        }
                    }
                    k--;
                }
                while (k >= 0 && char.IsWhiteSpace(cabecera[k]))
                    k--;
            }

            var finNombre = k;
            while (k >= 0 && (char.IsLetterOrDigit(cabecera[k]) || cabecera[k] == '_'))
                k--;

            if (k == finNombre)
                return null;

            return cabecera.Substring(k + 1, finNombre - k);
        }

        private static IReadOnlyList<string> ExtraerMotivos(string expresion)
        {
            var motivos = new List<string>();
            var i = 0;
            while (i < expresion.Length)
            {
                if (!TryDetectarInicioDeCadena(
                        expresion, i, out var prefijoLen, out var comillas, out var raw, out var verbatim))
                {
                    i++;
                    continue;
                }

                var inicioContenido = i + prefijoLen + (raw ? comillas : 1);
                var finContenido = inicioContenido;
                var siguiente = inicioContenido;

                if (raw)
                {
                    while (siguiente < expresion.Length)
                    {
                        if (expresion[siguiente] == '"')
                        {
                            var count = 0;
                            while (siguiente + count < expresion.Length && expresion[siguiente + count] == '"')
                                count++;
                            if (count >= comillas)
                            {
                                finContenido = siguiente;
                                siguiente += count;
                                break;
                            }
                            siguiente += count;
                        }
                        else
                        {
                            siguiente++;
                        }
                    }
                    if (siguiente > expresion.Length)
                        siguiente = expresion.Length;
                    if (finContenido < inicioContenido)
                    {
                        finContenido = expresion.Length;
                        siguiente = expresion.Length;
                    }
                }
                else if (verbatim)
                {
                    var j = inicioContenido;
                    while (j < expresion.Length)
                    {
                        if (expresion[j] == '"')
                        {
                            if (j + 1 < expresion.Length && expresion[j + 1] == '"')
                            {
                                j += 2;
                                continue;
                            }
                            break;
                        }
                        j++;
                    }
                    finContenido = j;
                    siguiente = Math.Min(j + 1, expresion.Length);
                }
                else
                {
                    var j = inicioContenido;
                    while (j < expresion.Length)
                    {
                        if (expresion[j] == '\\')
                        {
                            j += 2;
                            continue;
                        }
                        if (expresion[j] == '"')
                            break;
                        j++;
                    }
                    finContenido = Math.Min(j, expresion.Length);
                    siguiente = Math.Min(j + 1, expresion.Length);
                }

                var contenido = expresion.Substring(inicioContenido, finContenido - inicioContenido);
                if (verbatim)
                    contenido = contenido.Replace("\"\"", "\"", StringComparison.Ordinal);
                else if (!raw)
                    contenido = contenido.Replace("\\\"", "\"", StringComparison.Ordinal);

                motivos.Add(contenido);
                i = Math.Max(siguiente, i + 1);
            }

            if (motivos.Count == 0)
            {
                motivos.Add("<expresión>:" + Regex.Replace(expresion, @"\s+", " ").Trim());
            }

            return motivos.Distinct(StringComparer.Ordinal).ToList();
        }

        private static bool TryDetectarInicioDeCadena(
            string texto,
            int inicio,
            out int prefijoLen,
            out int comillas,
            out bool raw,
            out bool verbatim)
        {
            prefijoLen = 0;
            comillas = 0;
            raw = false;
            verbatim = false;

            var p = inicio;
            while (p < texto.Length && p - inicio < 2 && (texto[p] == '$' || texto[p] == '@'))
            {
                if (texto[p] == '@')
                    verbatim = true;
                p++;
            }

            if (p >= texto.Length || texto[p] != '"')
                return false;

            prefijoLen = p - inicio;
            var run = 0;
            while (p + run < texto.Length && texto[p + run] == '"')
                run++;

            if (run >= 3)
            {
                raw = true;
                comillas = run;
            }
            else
            {
                comillas = 1;
            }

            return true;
        }

        private static string BlanquearComentariosYCadenas(string fuente)
        {
            var resultado = fuente.ToCharArray();
            var n = fuente.Length;

            void Blanquear(int desde, int hasta)
            {
                for (var k = desde; k <= hasta && k < n; k++)
                {
                    if (resultado[k] != '\n' && resultado[k] != '\r')
                        resultado[k] = ' ';
                }
            }

            var i = 0;
            while (i < n)
            {
                var c = fuente[i];

                if (c == '/' && i + 1 < n && fuente[i + 1] == '/')
                {
                    var j = i + 2;
                    while (j < n && fuente[j] != '\n')
                        j++;
                    Blanquear(i, j - 1);
                    i = j;
                    continue;
                }

                if (c == '/' && i + 1 < n && fuente[i + 1] == '*')
                {
                    var j = i + 2;
                    while (j + 1 < n && !(fuente[j] == '*' && fuente[j + 1] == '/'))
                        j++;
                    j = Math.Min(n - 1, j + 1);
                    Blanquear(i, j);
                    i = j + 1;
                    continue;
                }

                if (c == '\'')
                {
                    var j = i + 1;
                    while (j < n)
                    {
                        if (fuente[j] == '\\')
                        {
                            j += 2;
                            continue;
                        }
                        if (fuente[j] == '\'' || fuente[j] == '\n')
                            break;
                        j++;
                    }
                    Blanquear(i, Math.Min(j, n - 1));
                    i = j + 1;
                    continue;
                }

                if (TryDetectarInicioDeCadena(
                        fuente, i, out var prefijoLen, out var comillas, out var raw, out var verbatim))
                {
                    if (raw)
                    {
                        var j = i + prefijoLen + comillas;
                        var cierre = -1;
                        while (j < n)
                        {
                            if (fuente[j] == '"')
                            {
                                var count = 0;
                                while (j + count < n && fuente[j + count] == '"')
                                    count++;
                                if (count >= comillas)
                                {
                                    cierre = j + count - 1;
                                    break;
                                }
                                j += count;
                            }
                            else
                            {
                                j++;
                            }
                        }
                        if (cierre < 0)
                            cierre = n - 1;
                        Blanquear(i, cierre);
                        i = cierre + 1;
                    }
                    else if (verbatim)
                    {
                        var j = i + prefijoLen + 1;
                        while (j < n)
                        {
                            if (fuente[j] == '"')
                            {
                                if (j + 1 < n && fuente[j + 1] == '"')
                                {
                                    j += 2;
                                    continue;
                                }
                                break;
                            }
                            j++;
                        }
                        Blanquear(i, Math.Min(j, n - 1));
                        i = j + 1;
                    }
                    else
                    {
                        var j = i + prefijoLen + 1;
                        while (j < n)
                        {
                            if (fuente[j] == '\\')
                            {
                                j += 2;
                                continue;
                            }
                            if (fuente[j] == '"' || fuente[j] == '\n')
                                break;
                            j++;
                        }
                        Blanquear(i, Math.Min(j, n - 1));
                        i = j + 1;
                    }
                    continue;
                }

                i++;
            }

            return new string(resultado);
        }
    }
}
