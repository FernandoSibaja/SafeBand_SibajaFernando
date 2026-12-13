using SafeBand.api.Models;

namespace SafeBand.api.Servicios;
public static class Ubicacion
{

    // Lecturas que se juntan para decidir dónde está: los nodos mandan cada 10 s, así que en 30 s cada nodo
    // aporta ~3 lecturas y se promedian (el RSSI brinca ±5–10 dB aunque la pulsera no se mueva).
    public static readonly TimeSpan Simultaneas = TimeSpan.FromSeconds(30);

    public record Lectura(DateTime Hora, int ZonaId, string Zona, int Rssi, int UmbralRssi, bool Puesta, bool Sos, bool BateriaBaja,
        int NodoId = 0, double? NodoX = null, double? NodoY = null);

    public record Calibracion(double Rssi1m, double N)
    {
        // Única calibración por defecto (pulsera en la muñeca, antena externa, prueba del 2026-11-16).
        // appsettings.json → "Ubicacion" puede cambiarla; si falta, se usa esta. Ver CHECKLIST punto 2.
        public static readonly Calibracion PorDefecto = new(-38.8, 3.6);

        public static Calibracion De(IConfiguration config) => new(
            config.GetValue("Ubicacion:Rssi1m", PorDefecto.Rssi1m),
            config.GetValue("Ubicacion:N", PorDefecto.N));
    }

    public record Posicion(double X, double Y, double Radio, int Nodos);

    private const double DistanciaMin = 0.3, DistanciaMax = 30, RadioMin = 1.5, RadioMax = 12;

    private const double MargenDb = 12;

    private const double HolguraFuerte = 2;

    public static double Distancia(double rssi, Calibracion c) =>
        Math.Clamp(Math.Pow(10, (c.Rssi1m - rssi) / (10 * c.N)), DistanciaMin, DistanciaMax);

    public static Posicion? Estimar(IEnumerable<Lectura> grupo, Calibracion c, double? anchoPlano = null, double? altoPlano = null)
    {
        var medidas = grupo.Where(l => l.NodoX is not null && l.NodoY is not null)
            .GroupBy(l => l.NodoId)
            .Select(g => (X: g.First().NodoX!.Value, Y: g.First().NodoY!.Value, Rssi: g.Average(l => l.Rssi)))
            .OrderByDescending(m => m.Rssi)
            .ToList();
        if (medidas.Count == 0) return null;

        var nodos = medidas.Where(m => m.Rssi >= medidas[0].Rssi - MargenDb)
            .Select(m => (m.X, m.Y, D: Distancia(m.Rssi, c)))
            .ToList();

        double x, y, radio;
        if (nodos.Count == 1)
        {
            (x, y, radio) = (nodos[0].X, nodos[0].Y, nodos[0].D);
        }
        else if (nodos.Count == 2)
        {
            var (a, b) = (nodos[0], nodos[1]);
            var separacion = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
            var t = a.D / (a.D + b.D);                      
            (x, y) = (a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
            radio = Math.Abs(separacion - (a.D + b.D)) / 2 + 2.5;   
        }
        else
        {
            // Centroide ponderado: promedio de las posiciones de los nodos, pesando más al que mejor la oye
            // (peso = 1/d²). Con el RSSI brincando ±10 dB es más estable que buscar dónde se cruzan los círculos
            // (esa búsqueda se iba a la solución "en espejo" fuera de la casa). Siempre queda entre los nodos.
            double sw = 0;
            x = y = 0;
            foreach (var n in nodos) { var w = 1 / (n.D * n.D); x += w * n.X; y += w * n.Y; sw += w; }
            x /= sw; y /= sw;

            // Incertidumbre: qué tan lejos queda el punto de lo que dice cada distancia
            double suma = 0, pesos = 0;
            foreach (var n in nodos)
            {
                var w = 1 / (n.D * n.D);
                var r = Math.Sqrt(Math.Pow(x - n.X, 2) + Math.Pow(y - n.Y, 2)) - n.D;
                suma += w * r * r; pesos += w;
            }
            radio = Math.Sqrt(suma / pesos) + RadioMin;
        }
        var fuerte = nodos[0];
        var limite = fuerte.D + HolguraFuerte;
        var lejania = Math.Sqrt(Math.Pow(x - fuerte.X, 2) + Math.Pow(y - fuerte.Y, 2));
        if (lejania > limite)
        {
            x = fuerte.X + (x - fuerte.X) * limite / lejania;
            y = fuerte.Y + (y - fuerte.Y) * limite / lejania;
            radio = Math.Max(radio, limite / 2);
        }

        if (anchoPlano is > 0) x = Math.Clamp(x, 0, anchoPlano.Value);
        if (altoPlano is > 0) y = Math.Clamp(y, 0, altoPlano.Value);
        return new Posicion(Math.Round(x, 1), Math.Round(y, 1), Math.Round(Math.Clamp(radio, RadioMin, RadioMax), 1), nodos.Count);
    }


    public record ZonaInfo(int Id, string Nombre, ModoUbicacion Modo, bool TieneNodos,
        double? X = null, double? Y = null, double? Ancho = null, double? Alto = null);

    public record Decision(int ZonaId, string Zona, string Metodo, bool Cerca, Posicion? Posicion);

    private const double RadioConfiable = 6;


    public static Decision Decidir(IReadOnlyCollection<Lectura> grupo, IReadOnlyDictionary<int, ZonaInfo> zonas,
        Calibracion c, double? anchoPlano = null, double? altoPlano = null)
    {
        var fuerte = MasFuerte(grupo);
        var p = Estimar(grupo, c, anchoPlano, altoPlano);
        if (EsDebil(fuerte))
            return new Decision(fuerte.ZonaId, fuerte.Zona, "Cercania", true, p);

        var modo = zonas.TryGetValue(fuerte.ZonaId, out var zf) ? zf.Modo : ModoUbicacion.PorNodo;
        if (modo == ModoUbicacion.PorNodo)
            return new Decision(fuerte.ZonaId, fuerte.Zona, "Nodo", false, p);

        if (p is not null && p.Radio <= RadioConfiable && ZonaDelPunto(p, zonas.Values) is { } z)
            return new Decision(z.Id, z.Nombre, "Triangulacion", false, p);

        return new Decision(fuerte.ZonaId, fuerte.Zona, "Nodo", false, p);
    }

    // Histéresis: para cambiar de cuarto, el nodo nuevo debe oírla al menos 5 dB mejor que el mejor nodo del
    // cuarto anterior (o ganar dos ventanas seguidas). En triangulación, el punto debe salir más de 1 m del cuarto.
    private const double MargenCambioDb = 5, MargenCambioMetros = 1;

    /// <summary>
    /// Evita los brincos entre cuartos: "anterior" es la decisión de la ventana previa y "actual" la de la última.
    /// Si no hay una razón clara para cambiar, se queda en el cuarto anterior. El punto se promedia con el anterior.
    /// </summary>
    public static Decision Estabilizar(Decision anterior, Decision actual, IReadOnlyCollection<Lectura> grupoActual,
        IReadOnlyDictionary<int, ZonaInfo> zonas)
    {
        var punto = Suavizar(anterior.Posicion, actual.Posicion);
        if (actual.ZonaId == anterior.ZonaId || actual.Cerca || anterior.Cerca) return actual with { Posicion = punto };

        bool seQueda;
        if (actual.Metodo == "Triangulacion" && actual.Posicion is { } p
            && zonas.TryGetValue(anterior.ZonaId, out var za) && za.X is not null)
        {
            seQueda = Lejania(za, p.X, p.Y) <= MargenCambioMetros;
        }
        else
        {
            // Mejor promedio de RSSI por zona en la última ventana
            var porZona = grupoActual
                .GroupBy(l => (l.ZonaId, l.NodoId))
                .Select(g => (g.Key.ZonaId, Promedio: g.Average(l => l.Rssi)))
                .GroupBy(n => n.ZonaId)
                .ToDictionary(g => g.Key, g => g.Max(n => n.Promedio));
            seQueda = porZona.TryGetValue(anterior.ZonaId, out var rssiAnterior)
                && porZona.TryGetValue(actual.ZonaId, out var rssiNueva)
                && rssiNueva - rssiAnterior < MargenCambioDb;
        }
        return seQueda ? anterior with { Posicion = punto } : actual with { Posicion = punto };
    }

    private static Posicion? Suavizar(Posicion? anterior, Posicion? actual) =>
        anterior is null || actual is null ? actual
            : new Posicion(Math.Round((anterior.X + actual.X) / 2, 1), Math.Round((anterior.Y + actual.Y) / 2, 1),
                Math.Max(anterior.Radio, actual.Radio), actual.Nodos);

    private static double Lejania(ZonaInfo z, double x, double y)
    {
        var dx = Math.Max(Math.Max(z.X!.Value - x, 0), x - (z.X.Value + z.Ancho!.Value));
        var dy = Math.Max(Math.Max(z.Y!.Value - y, 0), y - (z.Y.Value + z.Alto!.Value));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static ZonaInfo? ZonaDelPunto(Posicion p, IEnumerable<ZonaInfo> zonas)
    {
        var candidatas = zonas.Where(z => z.X is not null && !(z.Modo == ModoUbicacion.PorNodo && z.TieneNodos)).ToList();
        double Lejania(ZonaInfo z) => Ubicacion.Lejania(z, p.X, p.Y);

        var dentro = candidatas.Where(z => Lejania(z) == 0).MinBy(z => z.Ancho!.Value * z.Alto!.Value);
        if (dentro is not null) return dentro;
        var cercana = candidatas.MinBy(Lejania);
        return cercana is not null && Lejania(cercana) <= p.Radio ? cercana : null;
    }

    /// <summary>
    /// El nodo que mejor oye a la pulsera, por el PROMEDIO de sus lecturas en el grupo (no por un pico suelto).
    /// Devuelve una lectura de ese nodo con el RSSI promedio y el estado (puesta, SOS, batería) más reciente.
    /// </summary>
    public static Lectura MasFuerte(IReadOnlyCollection<Lectura> grupo)
    {
        var porNodo = grupo
            .GroupBy(l => (l.NodoId, l.ZonaId))
            .Select(g => (Ultima: g.MaxBy(l => l.Hora)!, Promedio: g.Average(l => l.Rssi)))
            .OrderByDescending(n => n.Promedio).ThenByDescending(n => n.Ultima.Hora)
            .First();
        var fuerte = porNodo.Ultima with { Rssi = (int)Math.Round(porNodo.Promedio) };
        var reciente = grupo.MaxBy(l => l.Hora)!;
        return fuerte with
        {
            Hora = reciente.Hora,
            Puesta = reciente.Puesta,
            Sos = grupo.Any(l => l.Sos),
            BateriaBaja = grupo.Any(l => l.BateriaBaja),
        };
    }

    public static bool EsDebil(Lectura l) => l.Rssi < l.UmbralRssi;

    public static List<List<Lectura>> Bloques(IEnumerable<Lectura> lecturasOrdenadas)
    {
        var resultado = new List<List<Lectura>>();
        var bloque = new List<Lectura>();
        foreach (var l in lecturasOrdenadas)
        {
            if (bloque.Count > 0 && l.Hora - bloque[0].Hora > Simultaneas)
            {
                resultado.Add(bloque);
                bloque = [];
            }
            bloque.Add(l);
        }
        if (bloque.Count > 0) resultado.Add(bloque);
        return resultado;
    }
    public static List<Lectura> PorMomento(IEnumerable<Lectura> lecturasOrdenadas) =>
        Bloques(lecturasOrdenadas).Select(MasFuerte).ToList();
}
