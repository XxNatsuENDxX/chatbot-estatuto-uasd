using System.Text;
using ChatbotEstatutoUasd.Web.Models;

namespace ChatbotEstatutoUasd.Web.Services.Rag;

/// <summary>
/// Motor de recuperación inteligente (RAG) sobre el Estatuto Orgánico de la UASD.
/// Combina BM25 sobre texto completo, ponderación por coincidencia en Títulos/Capítulos,
/// coincidencia de frases exactas del dominio universitario y detección de consultas fuera de alcance.
/// </summary>
public sealed class EstatutoRagService
{
    public const double UmbralRelevanciaMinima = 3.2;

    private static readonly string[] FrasesClave =
    [
        "claustro mayor",
        "claustro menor",
        "consejo universitario",
        "consejo directivo",
        "asamblea de facultad",
        "personal docente",
        "personal academico",
        "carrera academica",
        "carrera docente",
        "autonomia universitaria",
        "bienestar universitario",
        "bienestar estudiantil",
        "patrimonio universitario",
        "extension universitaria",
        "representacion estudiantil",
        "directores de escuela",
        "director de escuela",
        "regimen disciplinario",
        "tribunal disciplinario",
        "derechos de los estudiantes",
        "deberes de los estudiantes",
        "derechos del personal",
        "deberes del personal",
        "recintos centros y subcentros",
        "inviolabilidad de los recintos",
        "mision de la universidad",
        "es mision de la universidad",
        "son fines de la universidad",
        "funciones fundamentales",
        "organismos de gobierno"
    ];

    private sealed class IndexedDoc
    {
        public required EstatutoArticulo Articulo { get; init; }
        public required Dictionary<string, int> TermFreqBody { get; init; }
        public required HashSet<string> MetaTokens { get; init; }
        public required string TextoNormalizado { get; init; }
        public required string MetaNormalizada { get; init; }
        public int Length { get; init; }
    }

    private readonly EstatutoKnowledgeBase _kb;
    private readonly SpanishTextProcessor _nlp;
    private readonly List<IndexedDoc> _docs;
    private readonly Dictionary<string, double> _idf;
    private readonly double _avgDocLength;

    public EstatutoRagService(EstatutoKnowledgeBase kb, SpanishTextProcessor nlp)
    {
        _kb = kb;
        _nlp = nlp;

        _docs = new List<IndexedDoc>(_kb.Articulos.Count);
        Dictionary<string, int> docFreq = new(StringComparer.Ordinal);
        long totalLen = 0;

        foreach (EstatutoArticulo art in _kb.Articulos)
        {
            string metaRaw = $"{art.Etiqueta} {art.Titulo} {art.Capitulo} {art.Seccion}";
            List<string> bodyTokens = _nlp.Tokenizar(art.Texto, incluirPalabrasUasd: true);
            List<string> metaTokensList = _nlp.Tokenizar(metaRaw, incluirPalabrasUasd: false);

            Dictionary<string, int> tf = new(StringComparer.Ordinal);
            foreach (string tok in bodyTokens)
            {
                tf[tok] = tf.GetValueOrDefault(tok) + 1;
            }

            foreach (string tok in metaTokensList)
            {
                tf[tok] = tf.GetValueOrDefault(tok) + 2;
            }

            foreach (string uniqueTok in tf.Keys)
            {
                docFreq[uniqueTok] = docFreq.GetValueOrDefault(uniqueTok) + 1;
            }

            int docLen = bodyTokens.Count + (metaTokensList.Count * 2);
            totalLen += docLen;

            _docs.Add(new IndexedDoc
            {
                Articulo = art,
                TermFreqBody = tf,
                MetaTokens = metaTokensList.ToHashSet(StringComparer.Ordinal),
                TextoNormalizado = _nlp.Normalizar(art.Texto),
                MetaNormalizada = _nlp.Normalizar(metaRaw),
                Length = Math.Max(1, docLen)
            });
        }

        _avgDocLength = _docs.Count > 0 ? (double)totalLen / _docs.Count : 1.0;
        _idf = new Dictionary<string, double>(StringComparer.Ordinal);
        double nDocs = _docs.Count;

        foreach (var (term, df) in docFreq)
        {
            _idf[term] = Math.Log(1.0 + ((nDocs - df + 0.5) / (df + 0.5)));
        }
    }

    /// <summary>
    /// Recupera los artículos más relevantes del Estatuto Orgánico para una pregunta dada.
    /// </summary>
    public IReadOnlyList<ResultadoBusquedaRag> Buscar(
        string consulta,
        int maxResultados = 6,
        string? contextoConversacionAnterior = null)
    {
        if (string.IsNullOrWhiteSpace(consulta))
        {
            return [];
        }

        // Si la pregunta actual es corta o anafórica ("¿y sus deberes?", "¿quiénes lo integran?"),
        // combinarla con la consulta previa para preservar el tema conversacional.
        string consultaEfectiva = CombinarConContextoSiEsSeguimiento(consulta, contextoConversacionAnterior);
        string consultaNorm = _nlp.Normalizar(consultaEfectiva);

        List<int> articulosExplicitos = _nlp.ExtraerNumerosDeArticulo(consultaEfectiva);
        (List<string> terminosBase, List<string> terminosExpandidos) = _nlp.ExpandirConsulta(consultaEfectiva);

        if (terminosBase.Count == 0 && articulosExplicitos.Count == 0)
        {
            return [];
        }

        List<string> frasesEnConsulta = FrasesClave
            .Where(f => consultaNorm.Contains(f, StringComparison.Ordinal))
            .ToList();

        const double k1 = 1.5;
        const double b = 0.75;

        List<ResultadoBusquedaRag> resultados = [];

        foreach (IndexedDoc doc in _docs)
        {
            double score = 0.0;
            int coincidenciasBase = 0;
            int coincidenciasCuerpo = 0;

            // 1. Coincidencia directa por número de artículo solicitado
            if (doc.Articulo.NumeroArticulo.HasValue &&
                articulosExplicitos.Contains(doc.Articulo.NumeroArticulo.Value))
            {
                score += 35.0;
                coincidenciasBase++;
                coincidenciasCuerpo++;
            }

            // 2. Puntuación BM25 sobre términos base (peso completo)
            foreach (string term in terminosBase)
            {
                if (doc.TermFreqBody.TryGetValue(term, out int tf) &&
                    _idf.TryGetValue(term, out double idf))
                {
                    double num = tf * (k1 + 1.0);
                    double den = tf + (k1 * (1.0 - b + (b * (doc.Length / _avgDocLength))));
                    score += idf * (num / den);
                    coincidenciasBase++;

                    if (!doc.MetaTokens.Contains(term) || tf > 2)
                    {
                        coincidenciasCuerpo++;
                    }

                    if (doc.MetaTokens.Contains(term))
                    {
                        score += idf * 1.1;
                    }
                }
            }

            // 3. Puntuación por términos expandidos semánticamente (peso moderado para evitar ruido)
            foreach (string term in terminosExpandidos)
            {
                if (terminosBase.Contains(term))
                {
                    continue;
                }

                if (doc.TermFreqBody.TryGetValue(term, out int tf) &&
                    _idf.TryGetValue(term, out double idf))
                {
                    double num = tf * (k1 + 1.0);
                    double den = tf + (k1 * (1.0 - b + (b * (doc.Length / _avgDocLength))));
                    score += 0.45 * idf * (num / den);
                }
            }

            // 4. Boost fuerte por coincidencia de frases clave exactas del dominio UASD
            foreach (string frase in frasesEnConsulta)
            {
                if (doc.MetaNormalizada.Contains(frase, StringComparison.Ordinal))
                {
                    score += 10.0;
                }
                else if (doc.TextoNormalizado.Contains(frase, StringComparison.Ordinal))
                {
                    score += 6.5;
                }
            }

            // 5. Ajuste especial para definiciones institucionales iniciales (Art. 1..11) vs Glosario
            if (consultaNorm.Contains("que es la universidad", StringComparison.Ordinal) ||
                consultaNorm.Contains("que es la uasd", StringComparison.Ordinal))
            {
                if (doc.Articulo.NumeroArticulo is 1 or 2 or 3)
                {
                    score += 12.0;
                }
            }

            if (consultaNorm.Contains("mision", StringComparison.Ordinal) &&
                doc.TextoNormalizado.Contains("es mision de la universidad", StringComparison.Ordinal))
            {
                score += 16.0;
            }

            if (consultaNorm.Contains("fines", StringComparison.Ordinal) &&
                doc.TextoNormalizado.Contains("son fines de la universidad", StringComparison.Ordinal))
            {
                score += 14.0;
            }

            if (consultaNorm.Contains("como esta organizada", StringComparison.Ordinal) &&
                doc.Articulo.NumeroArticulo is 12 or 13 or 14)
            {
                score += 10.0;
            }

            if (consultaNorm.Contains("funciones fundamentales", StringComparison.Ordinal) &&
                doc.Articulo.NumeroArticulo is 4 or 8 or 9 or 10)
            {
                score += 8.5;
            }

            if (consultaNorm.Contains("disciplin", StringComparison.Ordinal) &&
                (doc.TextoNormalizado.Contains("disciplin", StringComparison.Ordinal) ||
                 doc.TextoNormalizado.Contains("sancion", StringComparison.Ordinal) ||
                 doc.TextoNormalizado.Contains("etica", StringComparison.Ordinal) ||
                 doc.TextoNormalizado.Contains("revocacion", StringComparison.Ordinal)))
            {
                score += 5.5;
            }

            // Exigir cobertura mínima real para evitar falsos positivos con preguntas ajenas al Estatuto
            // (ej. cuando una pregunta de 4-5 palabras coincide por azar en 1 palabra aislada).
            if (terminosBase.Count >= 3 &&
                coincidenciasBase < 2 &&
                frasesEnConsulta.Count == 0 &&
                articulosExplicitos.Count == 0)
            {
                score *= 0.25;
            }

            if (score <= 0 || (coincidenciasBase == 0 && frasesEnConsulta.Count == 0 && articulosExplicitos.Count == 0 && score < 6.0))
            {
                continue;
            }

            // Penalizar entradas del Glosario muy cortas frente a Artículos completos si ambos compiten,
            // salvo cuando el término buscado es el título exacto del Glosario.
            if (!doc.Articulo.NumeroArticulo.HasValue &&
                !doc.MetaNormalizada.Contains(consultaNorm, StringComparison.Ordinal))
            {
                score *= 0.85;
            }

            resultados.Add(new ResultadoBusquedaRag
            {
                Articulo = doc.Articulo,
                Puntaje = Math.Round(score, 2),
                FragmentoDestacado = ConstruirFragmento(doc.Articulo.Texto, terminosBase)
            });
        }

        return resultados
            .OrderByDescending(r => r.Puntaje)
            .ThenBy(r => r.Articulo.NumeroArticulo ?? int.MaxValue)
            .Take(maxResultados)
            .ToList();
    }

    /// <summary>
    /// Determina si los resultados recuperados superan el umbral mínimo de relevancia del Estatuto.
    /// </summary>
    public bool EsConsultaRelevante(IReadOnlyList<ResultadoBusquedaRag> resultados)
    {
        return resultados.Count > 0 && resultados[0].Puntaje >= UmbralRelevanciaMinima;
    }

    private string CombinarConContextoSiEsSeguimiento(string consulta, string? contextoAnterior)
    {
        if (string.IsNullOrWhiteSpace(contextoAnterior))
        {
            return consulta;
        }

        string norm = _nlp.Normalizar(consulta);
        string[] palabras = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool pareceSeguimiento = palabras.Length <= 5 ||
                                 norm.StartsWith("y ", StringComparison.Ordinal) ||
                                 norm.Contains("cuales son sus", StringComparison.Ordinal) ||
                                 norm.Contains("quienes lo", StringComparison.Ordinal) ||
                                 norm.Contains("explica mas", StringComparison.Ordinal) ||
                                 norm.Contains("dime mas", StringComparison.Ordinal);

        return pareceSeguimiento ? $"{contextoAnterior} {consulta}" : consulta;
    }

    private string ConstruirFragmento(string texto, List<string> terminosBase)
    {
        const int maxLen = 260;
        if (texto.Length <= maxLen)
        {
            return texto;
        }

        // Buscar la primera aparición de algún término clave para centrar el fragmento
        string lower = _nlp.Normalizar(texto);
        int bestPos = 0;

        foreach (string term in terminosBase)
        {
            int idx = lower.IndexOf(term, StringComparison.Ordinal);
            if (idx > 40)
            {
                bestPos = Math.Max(0, idx - 60);
                break;
            }
        }

        int len = Math.Min(maxLen, texto.Length - bestPos);
        StringBuilder sb = new();
        if (bestPos > 0)
        {
            sb.Append("...");
        }

        sb.Append(texto.AsSpan(bestPos, len).Trim());
        if (bestPos + len < texto.Length)
        {
            sb.Append("...");
        }

        return sb.ToString();
    }
}
