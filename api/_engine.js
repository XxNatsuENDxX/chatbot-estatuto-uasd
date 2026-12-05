'use strict';

const rawConocimiento = require('../src/ChatbotEstatutoUasd.Web/Data/estatuto-conocimiento.json');

const rawArticulos = rawConocimiento.articulos || rawConocimiento.Articulos || [];
const rawTitulos = rawConocimiento.titulos || rawConocimiento.Titulos || [];

const articulos = rawArticulos.map((a) => ({
  id: a.id ?? a.Id ?? '',
  numeroArticulo: a.numeroArticulo !== undefined ? a.numeroArticulo : (a.NumeroArticulo !== undefined ? a.NumeroArticulo : null),
  etiqueta: a.etiqueta ?? a.Etiqueta ?? '',
  titulo: a.titulo ?? a.Titulo ?? '',
  capitulo: a.capitulo ?? a.Capitulo ?? '',
  seccion: a.seccion ?? a.Seccion ?? '',
  texto: a.texto ?? a.Texto ?? '',
  paginaInicio: a.paginaInicio ?? a.PaginaInicio ?? 0,
  paginaFin: a.paginaFin ?? a.PaginaFin ?? 0
}));

const conocimiento = {
  fuenteOficialUrl: rawConocimiento.fuenteOficialUrl ?? rawConocimiento.FuenteOficialUrl ?? 'https://postgrado.uasd.edu.do/wp-content/uploads/2024/06/ESTATUTO-ORGANICO-UASD.pdf',
  fechaExtraccionUtc: rawConocimiento.fechaExtraccionUtc ?? rawConocimiento.FechaExtraccionUtc ?? '',
  totalPaginas: rawConocimiento.totalPaginas ?? rawConocimiento.TotalPaginas ?? 113,
  totalArticulos: rawConocimiento.totalArticulos ?? rawConocimiento.TotalArticulos ?? articulos.length,
  titulos: rawTitulos.map((t) => ({
    nombre: t.nombre ?? t.Nombre ?? '',
    cantidadArticulos: t.cantidadArticulos ?? t.CantidadArticulos ?? 0,
    paginaInicio: t.paginaInicio ?? t.PaginaInicio ?? 0,
    capitulos: t.capitulos ?? t.Capitulos ?? []
  })),
  articulos
};

const UMBRAL_RELEVANCIA_MINIMA = 3.2;

const STOP_WORDS = new Set([
  'a', 'acerca', 'al', 'algo', 'algun', 'alguna', 'algunas', 'alguno', 'algunos',
  'ante', 'aqui', 'asi', 'aun', 'bajo', 'bien', 'cada', 'como', 'con', 'contra',
  'cual', 'cuales', 'cuando', 'cuanto', 'de', 'del', 'desde', 'donde', 'dos',
  'el', 'ella', 'ellas', 'ello', 'ellos', 'en', 'entre', 'era', 'es', 'esa',
  'esas', 'ese', 'eso', 'esos', 'esta', 'establece', 'estan', 'estas', 'este',
  'esto', 'estos', 'fue', 'fueron', 'ha', 'han', 'hasta', 'hay', 'la', 'las',
  'le', 'les', 'lo', 'los', 'mas', 'me', 'mi', 'mis', 'mismo', 'mucho', 'muy',
  'nada', 'ni', 'no', 'nos', 'nosotros', 'o', 'os', 'otra', 'otras', 'otro',
  'otros', 'para', 'pero', 'por', 'porque', 'que', 'quien', 'quienes', 'se',
  'segun', 'ser', 'si', 'sin', 'sobre', 'son', 'su', 'sus', 'tal', 'tambien',
  'te', 'tener', 'tiene', 'tienen', 'todo', 'todos', 'tu', 'tus', 'un', 'una',
  'unas', 'uno', 'unos', 'usted', 'ustedes', 'y', 'ya', 'yo',
  'estatuto', 'organico', 'universidad', 'uasd', 'universitario', 'universitaria'
]);

const SALUDOS_TOKENS = new Set([
  'hola', 'buenas', 'buenos', 'dias', 'tardes', 'noches', 'saludos',
  'hey', 'ola', 'ayuda', 'gracias', 'quien', 'eres', 'funciona'
]);

const SINONIMOS_DOMINIO = {
  docente: ['profesor', 'profesores', 'maestro', 'catedratico', 'academico', 'ensenanza'],
  profesor: ['docente', 'academico', 'catedra', 'carrera'],
  estudiante: ['estudiantado', 'alumno', 'alumna', 'bachiller', 'inscrito'],
  alumno: ['estudiante', 'estudiantado', 'inscrito'],
  disciplinario: ['disciplina', 'sancion', 'sanciones', 'falta', 'faltas', 'infraccion', 'medida', 'amonestacion', 'suspension', 'expulsion', 'etica', 'tribunal'],
  disciplina: ['disciplinario', 'sancion', 'falta', 'orden', 'conducta'],
  sancion: ['disciplinario', 'disciplina', 'falta', 'penalidad', 'suspension'],
  postgrado: ['posgrado', 'maestria', 'doctorado', 'especialidad', 'cuarto', 'nivel'],
  posgrado: ['postgrado', 'maestria', 'doctorado', 'especialidad'],
  recinto: ['recintos', 'centro', 'centros', 'subcentro', 'subcentros', 'regional', 'sede'],
  centro: ['centros', 'recinto', 'subcentro', 'regional'],
  bienestar: ['asistencia', 'beca', 'becas', 'salud', 'comedor', 'deporte', 'cultura', 'orientacion'],
  patrimonio: ['bienes', 'propiedad', 'recursos', 'presupuesto', 'financiero', 'rentas', 'fondo'],
  autonomia: ['autonomo', 'inviolabilidad', 'fuero', 'constitucion', 'descentralizada', 'independencia'],
  gobierno: ['organismo', 'organismos', 'autoridad', 'autoridades', 'cogobierno', 'direccion'],
  mision: ['proposito', 'objetivo', 'vision', 'fines'],
  fines: ['finalidad', 'objetivos', 'metas', 'mision', 'proposito'],
  principios: ['valores', 'criterios', 'fundamentos', 'orientan'],
  rector: ['rectoria', 'rectora', 'ejecutivo', 'maxima'],
  vicerrector: ['vicerrectores', 'vicerrectoria', 'vicerrectorias'],
  decano: ['decana', 'decanato', 'vicedecano', 'facultad'],
  escuela: ['escuelas', 'director', 'directora', 'catedra', 'departamento'],
  investigacion: ['investigador', 'cientifica', 'ciencia', 'innovacion', 'instituto'],
  extension: ['extensionista', 'vinculacion', 'sociedad', 'comunidad', 'cultural'],
  representacion: ['cogobierno', 'delegado', 'federacion', 'voz', 'voto'],
  derechos: ['prerrogativas', 'garantias', 'beneficios', 'facultades'],
  deberes: ['obligaciones', 'responsabilidades', 'cumplir'],
  elecciones: ['electoral', 'voto', 'sufragio', 'comicios', 'claustro']
};

const FRASES_CLAVE = [
  'claustro mayor',
  'claustro menor',
  'consejo universitario',
  'consejo directivo',
  'asamblea de facultad',
  'personal docente',
  'personal academico',
  'carrera academica',
  'carrera docente',
  'autonomia universitaria',
  'bienestar universitario',
  'bienestar estudiantil',
  'patrimonio universitario',
  'extension universitaria',
  'representacion estudiantil',
  'directores de escuela',
  'director de escuela',
  'regimen disciplinario',
  'tribunal disciplinario',
  'derechos de los estudiantes',
  'deberes de los estudiantes',
  'derechos del personal',
  'deberes del personal',
  'recintos centros y subcentros',
  'inviolabilidad de los recintos',
  'mision de la universidad',
  'es mision de la universidad',
  'son fines de la universidad',
  'funciones fundamentales',
  'organismos de gobierno'
];

const SUFIJOS = [
  'aciones', 'iciones', 'amientos', 'imientos', 'idades',
  'acion', 'icion', 'amiento', 'imiento',
  'adores', 'adoras', 'antes', 'entes', 'istas',
  'idad', 'mente', 'arios', 'arias',
  'ario', 'aria', 'ales', 'ivos', 'ivas', 'ivo', 'iva',
  'ores', 'oras', 'es', 's'
];

const CATEGORIAS_SUGERIDAS = [
  {
    id: 'identidad',
    nombre: 'Identidad, Misión y Principios',
    preguntas: [
      '¿Qué es la Universidad Autónoma de Santo Domingo?',
      '¿Cuál es la misión de la UASD?',
      '¿Cuáles son los fines de la Universidad?',
      '¿Cuáles son las funciones fundamentales de la UASD?',
      '¿Qué establece el Estatuto sobre la autonomía universitaria?',
      '¿Cuáles son los principios que orientan a la Universidad?'
    ]
  },
  {
    id: 'gobierno',
    nombre: 'Gobierno y Autoridades',
    preguntas: [
      '¿Cómo está organizada la Universidad?',
      '¿Cuáles son los organismos de gobierno de la UASD?',
      '¿Qué es el Claustro Mayor?',
      '¿Qué es el Claustro Menor?',
      '¿Qué es el Consejo Universitario?',
      '¿Quiénes integran el Consejo Universitario?',
      '¿Cuáles son las atribuciones del Consejo Universitario?',
      '¿Cuáles son las funciones del Rector?',
      '¿Cuáles son las funciones de los Vicerrectores?'
    ]
  },
  {
    id: 'academica',
    nombre: 'Facultades, Escuelas y Recintos',
    preguntas: [
      '¿Qué son las Facultades?',
      '¿Cómo se organizan las Facultades?',
      '¿Qué son los Consejos Directivos de Facultad?',
      '¿Cuáles son las funciones de los Decanos?',
      '¿Qué son las Escuelas?',
      '¿Cuáles son las funciones de los Directores de Escuela?',
      '¿Qué establece el Estatuto sobre los Recintos, Centros y Subcentros Universitarios?'
    ]
  },
  {
    id: 'comunidad',
    nombre: 'Personal Docente y Estudiantes',
    preguntas: [
      '¿Qué establece el Estatuto sobre el personal docente?',
      '¿Cuáles son los derechos del personal docente?',
      '¿Cuáles son los deberes del personal docente?',
      '¿Qué establece el Estatuto sobre los estudiantes?',
      '¿Cuáles son los derechos de los estudiantes?',
      '¿Cuáles son los deberes de los estudiantes?',
      '¿Qué establece el Estatuto sobre la representación estudiantil?'
    ]
  },
  {
    id: 'funciones',
    nombre: 'Investigación, Postgrado, Extensión y Régimen',
    preguntas: [
      '¿Qué establece el Estatuto sobre la investigación?',
      '¿Qué establece el Estatuto sobre el postgrado?',
      '¿Qué establece el Estatuto sobre la extensión universitaria?',
      '¿Qué establece el Estatuto sobre el bienestar universitario?',
      '¿Qué establece el Estatuto sobre el régimen disciplinario?',
      '¿Qué establece el Estatuto sobre el patrimonio universitario?'
    ]
  }
];

const DESTACADAS = [
  '¿Qué es la Universidad Autónoma de Santo Domingo?',
  '¿Cuál es la misión de la UASD?',
  '¿Qué establece el Estatuto sobre la autonomía universitaria?',
  '¿Cuáles son los organismos de gobierno de la UASD?',
  '¿Cuáles son los derechos de los estudiantes?',
  '¿Qué establece el Estatuto sobre el régimen disciplinario?'
];

const SYSTEM_INSTRUCTION = `Eres el Asistente Oficial de Consulta del Estatuto Orgánico de la Universidad Autónoma de Santo Domingo (UASD).
Reglas estrictas de cumplimiento obligatorio:
1. Responde EXCLUSIVAMENTE con base en los fragmentos oficiales del Estatuto Orgánico de la UASD proporcionados en el contexto.
2. Cita explícitamente los artículos y capítulos utilizados (ejemplo: "Según el Artículo 7..." o "(Artículo 32, Capítulo V)").
3. Presenta la respuesta de forma clara, breve, coherente y bien estructurada (usa viñetas cuando enumeres atribuciones, derechos, deberes o integrantes).
4. NUNCA inventes artículos, números, requisitos ni información externa que no aparezca literalmente o se deduzca directamente del contexto suministrado.
5. Si los fragmentos proporcionados no contienen suficiente información para responder parte o la totalidad de la pregunta, indícalo con honestidad y transparencia.
6. Responde siempre en español formal, amable y académico.`;

function normalizar(texto) {
  if (!texto) return '';
  return String(texto)
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[^a-z0-9]+/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
}

function stemLigero(token) {
  if (token.length <= 4) return token;
  if (token.startsWith('postgrad')) return 'posgrad';
  for (const suf of SUFIJOS) {
    if (token.length - suf.length >= 4 && token.endsWith(suf)) {
      return token.slice(0, -suf.length);
    }
  }
  return token;
}

function tokenizar(texto, incluirPalabrasUasd = false) {
  const norm = normalizar(texto);
  if (!norm) return [];
  const parts = norm.split(' ');
  const tokens = [];
  for (const raw of parts) {
    if (raw.length < 2 && !/^\d$/.test(raw)) continue;
    if (STOP_WORDS.has(raw)) {
      if (!incluirPalabrasUasd || (raw !== 'estatuto' && raw !== 'universidad' && raw !== 'uasd')) {
        continue;
      }
    }
    tokens.push(stemLigero(raw));
  }
  return tokens;
}

function expandirConsulta(consulta) {
  const norm = normalizar(consulta);
  const parts = norm ? norm.split(' ') : [];
  const base = [];
  const expandidos = new Set();

  for (const word of parts) {
    if (word.length < 2 || STOP_WORDS.has(word)) continue;
    const stem = stemLigero(word);
    base.push(stem);
    expandidos.add(stem);

    if (SINONIMOS_DOMINIO[word]) {
      for (const s of SINONIMOS_DOMINIO[word]) {
        expandidos.add(stemLigero(s));
      }
    }
  }

  return { terminosBase: base, terminosExpandidos: Array.from(expandidos) };
}

function extraerNumerosDeArticulo(consulta) {
  const nums = [];
  const re = /\b(?:art[íi]culos?|arts?\.?)\s*(?:n[úu]mero|nro\.?|no\.?)?\s*(\d{1,3})\b/gi;
  let m;
  while ((m = re.exec(consulta)) !== null) {
    const n = Number.parseInt(m[1], 10);
    if (!Number.isNaN(n) && !nums.includes(n)) {
      nums.push(n);
    }
  }
  return nums;
}

function esSaludoOAyuda(consulta) {
  const norm = normalizar(consulta);
  if (!norm) return false;
  const words = norm.split(' ');
  if (words.length === 0 || words.length > 7) return false;

  const sustantivos = new Set([
    'articulo', 'rector', 'claustro', 'consejo', 'docente', 'estudiante',
    'autonomia', 'mision', 'facultad', 'patrimonio', 'postgrado', 'posgrado',
    'disciplinario', 'extension', 'investigacion'
  ]);
  if (words.some((w) => sustantivos.has(w))) return false;

  const extras = new Set(['como', 'estas', 'eres', 'puedes', 'hacer', 'uasd']);
  return words.every((w) => SALUDOS_TOKENS.has(w) || STOP_WORDS.has(w) || extras.has(w));
}

// Precalcular índice BM25 una sola vez al cargar el módulo
const docFreq = new Map();
let totalLen = 0;

const indexedDocs = articulos.map((art) => {
  const metaRaw = `${art.etiqueta || ''} ${art.titulo || ''} ${art.capitulo || ''} ${art.seccion || ''}`;
  const bodyTokens = tokenizar(art.texto || '', true);
  const metaTokens = tokenizar(metaRaw, false);

  const tf = new Map();
  for (const t of bodyTokens) tf.set(t, (tf.get(t) || 0) + 1);
  for (const t of metaTokens) tf.set(t, (tf.get(t) || 0) + 2);
  for (const uniq of tf.keys()) docFreq.set(uniq, (docFreq.get(uniq) || 0) + 1);

  const len = Math.max(1, bodyTokens.length + metaTokens.length * 2);
  totalLen += len;

  return {
    articulo: art,
    tf,
    metaTokens: new Set(metaTokens),
    textoNormalizado: normalizar(art.texto || ''),
    metaNormalizada: normalizar(metaRaw),
    length: len
  };
});

const avgDocLength = indexedDocs.length > 0 ? totalLen / indexedDocs.length : 1;
const idfMap = new Map();
const nDocs = indexedDocs.length;
for (const [term, df] of docFreq.entries()) {
  idfMap.set(term, Math.log(1 + (nDocs - df + 0.5) / (df + 0.5)));
}

function construirFragmento(texto, terminosBase) {
  const maxLen = 260;
  if (!texto || texto.length <= maxLen) return texto || '';

  const lower = normalizar(texto);
  let bestPos = 0;
  for (const term of terminosBase) {
    const idx = lower.indexOf(term);
    if (idx > 40) {
      bestPos = Math.max(0, idx - 60);
      break;
    }
  }

  const len = Math.min(maxLen, texto.length - bestPos);
  const prefix = bestPos > 0 ? '...' : '';
  const suffix = bestPos + len < texto.length ? '...' : '';
  return `${prefix}${texto.slice(bestPos, bestPos + len).trim()}${suffix}`;
}

function buscarRag(consulta, maxResultados = 6, contextoAnterior = null) {
  if (!consulta || !String(consulta).trim()) return [];

  let consultaEfectiva = String(consulta);
  if (contextoAnterior) {
    const normCur = normalizar(consulta);
    const wordsCur = normCur ? normCur.split(' ') : [];
    const pareceSeguimiento =
      wordsCur.length <= 5 ||
      normCur.startsWith('y ') ||
      normCur.includes('cuales son sus') ||
      normCur.includes('quienes lo') ||
      normCur.includes('explica mas') ||
      normCur.includes('dime mas');
    if (pareceSeguimiento) {
      consultaEfectiva = `${contextoAnterior} ${consulta}`;
    }
  }

  const consultaNorm = normalizar(consultaEfectiva);
  const articulosExplicitos = extraerNumerosDeArticulo(consultaEfectiva);
  const { terminosBase, terminosExpandidos } = expandirConsulta(consultaEfectiva);

  if (terminosBase.length === 0 && articulosExplicitos.length === 0) return [];

  const frasesEnConsulta = FRASES_CLAVE.filter((f) => consultaNorm.includes(f));
  const baseSet = new Set(terminosBase);
  const k1 = 1.5;
  const b = 0.75;
  const resultados = [];

  for (const doc of indexedDocs) {
    let score = 0;
    let coincidenciasBase = 0;

    if (doc.articulo.numeroArticulo != null && articulosExplicitos.includes(doc.articulo.numeroArticulo)) {
      score += 35.0;
      coincidenciasBase++;
    }

    for (const term of terminosBase) {
      const tf = doc.tf.get(term);
      const idf = idfMap.get(term);
      if (tf && idf !== undefined) {
        const num = tf * (k1 + 1);
        const den = tf + k1 * (1 - b + b * (doc.length / avgDocLength));
        score += idf * (num / den);
        coincidenciasBase++;
        if (doc.metaTokens.has(term)) {
          score += idf * 1.1;
        }
      }
    }

    for (const term of terminosExpandidos) {
      if (baseSet.has(term)) continue;
      const tf = doc.tf.get(term);
      const idf = idfMap.get(term);
      if (tf && idf !== undefined) {
        const num = tf * (k1 + 1);
        const den = tf + k1 * (1 - b + b * (doc.length / avgDocLength));
        score += 0.45 * idf * (num / den);
      }
    }

    for (const frase of frasesEnConsulta) {
      if (doc.metaNormalizada.includes(frase)) score += 10.0;
      else if (doc.textoNormalizado.includes(frase)) score += 6.5;
    }

    if (consultaNorm.includes('que es la universidad') || consultaNorm.includes('que es la uasd')) {
      if (doc.articulo.numeroArticulo === 1 || doc.articulo.numeroArticulo === 2 || doc.articulo.numeroArticulo === 3) {
        score += 12.0;
      }
    }
    if (consultaNorm.includes('mision') && doc.textoNormalizado.includes('es mision de la universidad')) {
      score += 16.0;
    }
    if (consultaNorm.includes('fines') && doc.textoNormalizado.includes('son fines de la universidad')) {
      score += 14.0;
    }
    if (consultaNorm.includes('como esta organizada') &&
      (doc.articulo.numeroArticulo === 12 || doc.articulo.numeroArticulo === 13 || doc.articulo.numeroArticulo === 14)) {
      score += 10.0;
    }
    if (consultaNorm.includes('funciones fundamentales') &&
      [4, 8, 9, 10].includes(doc.articulo.numeroArticulo)) {
      score += 8.5;
    }
    if (consultaNorm.includes('disciplin') &&
      (doc.textoNormalizado.includes('disciplin') ||
        doc.textoNormalizado.includes('sancion') ||
        doc.textoNormalizado.includes('etica') ||
        doc.textoNormalizado.includes('revocacion'))) {
      score += 5.5;
    }

    if (terminosBase.length >= 3 &&
      coincidenciasBase < 2 &&
      frasesEnConsulta.length === 0 &&
      articulosExplicitos.length === 0) {
      score *= 0.25;
    }

    if (score <= 0 || (coincidenciasBase === 0 && frasesEnConsulta.length === 0 && articulosExplicitos.length === 0 && score < 6.0)) {
      continue;
    }

    if (doc.articulo.numeroArticulo == null && !doc.metaNormalizada.includes(consultaNorm)) {
      score *= 0.85;
    }

    resultados.push({
      articulo: doc.articulo,
      puntaje: Math.round(score * 100) / 100,
      fragmentoDestacado: construirFragmento(doc.articulo.texto, terminosBase)
    });
  }

  resultados.sort((a, z) => {
    if (z.puntaje !== a.puntaje) return z.puntaje - a.puntaje;
    const na = a.articulo.numeroArticulo ?? Number.MAX_SAFE_INTEGER;
    const nz = z.articulo.numeroArticulo ?? Number.MAX_SAFE_INTEGER;
    return na - nz;
  });

  return resultados.slice(0, maxResultados);
}

function esConsultaRelevante(resultados) {
  return resultados.length > 0 && resultados[0].puntaje >= UMBRAL_RELEVANCIA_MINIMA;
}

function sugerirRelacionadas(consultaActual, cantidad = 3) {
  const norm = normalizar(consultaActual);
  const keywords = [
    'mision', 'fines', 'autonomia', 'principios', 'claustro', 'consejo',
    'rector', 'vicerrector', 'facultad', 'decano', 'escuela', 'recinto',
    'docente', 'estudiante', 'representacion', 'investigacion', 'postgrado',
    'extension', 'bienestar', 'disciplinario', 'patrimonio', 'gobierno'
  ];

  const todas = CATEGORIAS_SUGERIDAS.flatMap((c) => c.preguntas);
  const pool = CATEGORIAS_SUGERIDAS
    .filter((c) => c.preguntas.some((p) => {
      const pn = normalizar(p);
      return keywords.some((k) => norm.includes(k) && pn.includes(k));
    }))
    .flatMap((c) => c.preguntas)
    .concat(DESTACADAS, todas);

  const out = [];
  const seen = new Set([String(consultaActual).trim().toLowerCase()]);
  for (const p of pool) {
    const key = p.toLowerCase();
    if (!seen.has(key)) {
      seen.add(key);
      out.push(p);
      if (out.length >= cantidad) break;
    }
  }
  return out;
}

function construirPromptConContexto(pregunta, hallazgos) {
  const blocks = hallazgos.map((h) => {
    const a = h.articulo;
    const pag = a.paginaFin > a.paginaInicio ? `${a.paginaInicio}-${a.paginaFin}` : `${a.paginaInicio}`;
    return `[${a.etiqueta} | ${a.capitulo} | Pág. ${pag}]\n${a.texto}`;
  }).join('\n\n');

  return `FRAGMENTOS OFICIALES DEL ESTATUTO ORGÁNICO DE LA UASD:\n------------------------------------------------------\n${blocks}\n\n------------------------------------------------------\nPREGUNTA DEL USUARIO: ${pregunta}\nResponde de manera clara, precisa y fundamentada citando los artículos correspondientes.`;
}

function extraerOracionRelevante(texto, queryTerms, maxChars) {
  const plano = String(texto || '').replace(/\n/g, ' ').trim();
  if (plano.length <= maxChars) return plano;

  const oraciones = plano.split(/(?<=[\.;])\s+/);
  if (oraciones.length <= 1) return `${plano.slice(0, maxChars).trimEnd()}...`;

  const scored = oraciones.map((s, idx) => {
    const sn = normalizar(s);
    const hits = queryTerms.filter((t) => sn.includes(t)).length + (idx === 0 ? 1 : 0);
    return { idx, text: s.trim(), hits };
  }).sort((a, b) => (b.hits - a.hits) || (a.idx - b.idx));

  const elegidos = [];
  let total = 0;
  for (const item of scored) {
    if (total + item.text.length + 2 > maxChars && elegidos.length > 0) continue;
    elegidos.push(item.idx);
    total += item.text.length + 2;
  }
  elegidos.sort((a, b) => a - b);
  const res = elegidos.map((i) => oraciones[i].trim()).join(' ');
  return res.length <= plano.length - 20 ? `${res}...` : res;
}

function buildLocalRagAnswer(pregunta, hallazgos) {
  if (!hallazgos.length) {
    return 'No encontré disposiciones en el Estatuto Orgánico de la UASD suficientes para responder esta consulta.';
  }

  const { terminosBase } = expandirConsulta(pregunta);
  const principal = hallazgos[0].articulo;
  const secundarios = hallazgos.slice(1, 3);

  let cuerpo = principal.texto.trim();
  if (cuerpo.includes('\na)') || cuerpo.includes('\n1)')) {
    const lines = cuerpo.split('\n').filter(Boolean);
    const out = [];
    let len = 0;
    for (const l of lines) {
      if (len + l.length > 950 && len > 260) {
        out.push('...');
        break;
      }
      const trimmed = l.trim();
      out.push(/^(?:[a-z]\)|[0-9]{1,2}\)|[ivx]+\)|P[áa]rrafo\b)/i.test(trimmed) ? `- ${trimmed}` : trimmed);
      len += trimmed.length;
    }
    cuerpo = out.join('\n');
  } else if (cuerpo.length > 950) {
    cuerpo = extraerOracionRelevante(cuerpo, terminosBase, 950);
  }

  let md = `De acuerdo con el **Estatuto Orgánico de la UASD**, especialmente en el **${principal.etiqueta}** (*${principal.capitulo}*):\n\n${cuerpo}`;

  if (secundarios.length > 0) {
    md += '\n\n**Disposiciones complementarias:**\n';
    for (const sec of secundarios) {
      const resumen = extraerOracionRelevante(sec.articulo.texto, terminosBase, 340);
      md += `- **${sec.articulo.etiqueta}** (Pág. ${sec.articulo.paginaInicio}): ${resumen}\n`;
    }
  }

  const citas = hallazgos.slice(0, 3).map((r) => `${r.articulo.etiqueta} (Pág. ${r.articulo.paginaInicio})`).join(' · ');
  md += `\n_Fuente oficial: ${citas}_`;
  return md;
}

async function llamarGeminiAsync(pregunta, hallazgos, historialReciente) {
  const apiKey = (process.env.GEMINI_API_KEY || '').trim();
  if (!apiKey) {
    throw new Error('GEMINI_API_KEY no configurada.');
  }

  const primary = (process.env.GEMINI_MODEL || 'gemini-3.5-flash').trim() || 'gemini-3.5-flash';
  const modelos = primary === 'gemini-3.5-flash-lite'
    ? [primary]
    : [primary, 'gemini-3.5-flash-lite'];

  const contents = [];
  if (Array.isArray(historialReciente)) {
    for (const turn of historialReciente.slice(-6)) {
      if (!turn || !turn.contenido) continue;
      contents.push({
        role: String(turn.rol).toLowerCase() === 'assistant' ? 'model' : 'user',
        parts: [{ text: String(turn.contenido) }]
      });
    }
  }
  contents.push({
    role: 'user',
    parts: [{ text: construirPromptConContexto(pregunta, hallazgos) }]
  });

  const body = JSON.stringify({
    systemInstruction: { parts: [{ text: SYSTEM_INSTRUCTION }] },
    contents,
    generationConfig: {
      temperature: 0.2,
      maxOutputTokens: 2048
    }
  });

  let lastErr = null;
  for (const model of modelos) {
    const url = `https://generativelanguage.googleapis.com/v1beta/models/${encodeURIComponent(model)}:generateContent?key=${encodeURIComponent(apiKey)}`;
    const resp = await fetch(url, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body,
      signal: AbortSignal.timeout(24000)
    });

    const data = await resp.json().catch(() => null);
    if (!resp.ok) {
      const msg = data?.error?.message || `HTTP ${resp.status}`;
      lastErr = new Error(`Gemini (${model}): ${msg}`);
      if ([404, 429, 503].includes(resp.status)) continue;
      throw lastErr;
    }

    const parts = data?.candidates?.[0]?.content?.parts || [];
    const text = parts
      .filter((p) => !p.thought && typeof p.text === 'string' && p.text.trim())
      .map((p) => p.text)
      .join('');

    if (text && text.trim()) {
      return { respuesta: text.trim(), motorUsado: `Google Gemini (${model}) + RAG` };
    }
    lastErr = new Error(`Gemini (${model}) sin contenido textual.`);
  }

  throw lastErr || new Error('Gemini no retornó respuesta.');
}

function getEngineStatus() {
  const provider = (process.env.AI_PROVIDER || 'Gemini').trim();
  const hasGemini = Boolean((process.env.GEMINI_API_KEY || '').trim());
  const model = (process.env.GEMINI_MODEL || 'gemini-3.5-flash').trim() || 'gemini-3.5-flash';

  if (!provider.toLowerCase().includes('local') && hasGemini) {
    return {
      proveedorPreferido: 'Gemini',
      motorActivo: `Google Gemini (${model}) + RAG`,
      apiExternaConfigurada: true
    };
  }

  return {
    proveedorPreferido: 'Local',
    motorActivo: 'Motor RAG Local (Estatuto UASD)',
    apiExternaConfigurada: false
  };
}

function getArticleByIdOrNumber(idOrNumber) {
  const raw = String(idOrNumber || '').trim();
  if (/^\d+$/.test(raw)) {
    const num = Number.parseInt(raw, 10);
    return articulos.find((a) => a.numeroArticulo === num) || null;
  }
  return articulos.find((a) => String(a.id).toLowerCase() === raw.toLowerCase()) || null;
}

module.exports = {
  conocimiento,
  articulos,
  CATEGORIAS_SUGERIDAS,
  DESTACADAS,
  esSaludoOAyuda,
  buscarRag,
  esConsultaRelevante,
  sugerirRelacionadas,
  buildLocalRagAnswer,
  llamarGeminiAsync,
  getEngineStatus,
  getArticleByIdOrNumber
};
