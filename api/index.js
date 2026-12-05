'use strict';

const crypto = require('crypto');
const engine = require('./_engine');

// Almacén ligero en memoria warm (respaldo adicional; el frontend usa localStorage en modo serverless)
const warmConversations = new Map();

function setCors(res) {
  res.setHeader('Access-Control-Allow-Origin', '*');
  res.setHeader('Access-Control-Allow-Methods', 'GET, POST, DELETE, OPTIONS');
  res.setHeader('Access-Control-Allow-Headers', 'Content-Type');
}

async function parseJsonBody(req) {
  if (req.body && typeof req.body === 'object') {
    return req.body;
  }
  if (typeof req.body === 'string' && req.body.trim()) {
    return JSON.parse(req.body);
  }
  return await new Promise((resolve, reject) => {
    let raw = '';
    req.on('data', (chunk) => {
      raw += chunk;
    });
    req.on('end', () => {
      if (!raw.trim()) return resolve({});
      try {
        resolve(JSON.parse(raw));
      } catch (err) {
        reject(err);
      }
    });
    req.on('error', reject);
  });
}

function extractApiPath(req) {
  if (req.query && typeof req.query.__path === 'string') {
    return `/${req.query.__path.replace(/^\/+/, '')}`;
  }
  const url = new URL(req.url || '/api/health', 'http://localhost');
  return url.pathname.replace(/^\/api/, '') || '/';
}

function saveWarmTurn(conversacionId, pregunta, respuesta, motorUsado, fuentes, fechaUtc) {
  const existing = warmConversations.get(conversacionId) || {
    id: conversacionId,
    titulo: pregunta.length <= 64 ? pregunta : `${pregunta.slice(0, 61).trimEnd()}...`,
    fechaCreacionUtc: fechaUtc,
    fechaActualizacionUtc: fechaUtc,
    mensajes: []
  };
  existing.fechaActualizacionUtc = fechaUtc;
  existing.mensajes.push(
    { id: existing.mensajes.length + 1, rol: 'user', contenido: pregunta, motorUsado: null, fuentes: [], fechaUtc },
    { id: existing.mensajes.length + 2, rol: 'assistant', contenido: respuesta, motorUsado, fuentes, fechaUtc }
  );
  warmConversations.set(conversacionId, existing);
}

module.exports = async (req, res) => {
  setCors(res);
  if (req.method === 'OPTIONS') {
    return res.status(204).end();
  }

  try {
    const subPath = extractApiPath(req);
    const method = (req.method || 'GET').toUpperCase();

    // GET /api/health
    if (method === 'GET' && subPath === '/health') {
      const status = engine.getEngineStatus();
      return res.status(200).json({
        estado: 'activo',
        servicio: 'Chatbot Estatuto Orgánico UASD',
        proveedorPreferido: status.proveedorPreferido,
        motorActivo: status.motorActivo,
        apiExternaConfigurada: status.apiExternaConfigurada,
        persistencia: 'cliente',
        totalPaginas: engine.conocimiento.totalPaginas,
        totalEntradas: engine.conocimiento.totalArticulos,
        totalArticulos: engine.articulos.filter((a) => a.numeroArticulo != null).length,
        totalGlosario: engine.articulos.filter((a) => a.numeroArticulo == null).length,
        fuenteOficialUrl: engine.conocimiento.fuenteOficialUrl
      });
    }

    // GET /api/preguntas-sugeridas
    if (method === 'GET' && subPath === '/preguntas-sugeridas') {
      const totalPreguntas = engine.CATEGORIAS_SUGERIDAS.reduce((acc, c) => acc + c.preguntas.length, 0);
      return res.status(200).json({
        totalPreguntas,
        destacadas: engine.DESTACADAS,
        categorias: engine.CATEGORIAS_SUGERIDAS
      });
    }

    // GET /api/estatuto/resumen
    if (method === 'GET' && subPath === '/estatuto/resumen') {
      return res.status(200).json({
        fuenteOficialUrl: engine.conocimiento.fuenteOficialUrl,
        fechaExtraccionUtc: engine.conocimiento.fechaExtraccionUtc,
        totalPaginas: engine.conocimiento.totalPaginas,
        totalArticulos: engine.conocimiento.totalArticulos,
        titulos: engine.conocimiento.titulos
      });
    }

    // GET /api/estatuto/buscar?q=...&limite=...
    if (method === 'GET' && subPath === '/estatuto/buscar') {
      const url = new URL(req.url || '/api/estatuto/buscar', 'http://localhost');
      const q = (req.query?.q ?? url.searchParams.get('q') ?? '').trim();
      if (!q) {
        return res.status(400).json({ error: "El parámetro de búsqueda 'q' es obligatorio." });
      }
      const limRaw = Number.parseInt(req.query?.limite ?? url.searchParams.get('limite') ?? '8', 10);
      const limite = Number.isNaN(limRaw) ? 8 : Math.min(20, Math.max(1, limRaw));
      const resultados = engine.buscarRag(q, limite);

      return res.status(200).json({
        consulta: q,
        total: resultados.length,
        resultados: resultados.map((r) => ({
          id: r.articulo.id,
          numeroArticulo: r.articulo.numeroArticulo,
          etiqueta: r.articulo.etiqueta,
          titulo: r.articulo.titulo,
          capitulo: r.articulo.capitulo,
          paginaInicio: r.articulo.paginaInicio,
          paginaFin: r.articulo.paginaFin,
          puntaje: r.puntaje,
          fragmentoDestacado: r.fragmentoDestacado
        }))
      });
    }

    // GET /api/estatuto/articulo/:id
    if (method === 'GET' && subPath.startsWith('/estatuto/articulo/')) {
      const idOrNum = decodeURIComponent(subPath.slice('/estatuto/articulo/'.length));
      const art = engine.getArticleByIdOrNumber(idOrNum);
      if (!art) {
        return res.status(404).json({ error: `No se encontró el artículo '${idOrNum}' en el Estatuto.` });
      }
      return res.status(200).json(art);
    }

    // GET /api/conversaciones
    if (method === 'GET' && subPath === '/conversaciones') {
      const lista = Array.from(warmConversations.values())
        .map((c) => ({
          id: c.id,
          titulo: c.titulo,
          fechaCreacionUtc: c.fechaCreacionUtc,
          fechaActualizacionUtc: c.fechaActualizacionUtc,
          totalMensajes: c.mensajes.length
        }))
        .sort((a, b) => new Date(b.fechaActualizacionUtc) - new Date(a.fechaActualizacionUtc));
      return res.status(200).json(lista);
    }

    // GET / DELETE /api/conversaciones/:id
    if (subPath.startsWith('/conversaciones/')) {
      const cid = decodeURIComponent(subPath.slice('/conversaciones/'.length));
      if (method === 'GET') {
        const conv = warmConversations.get(cid);
        return conv
          ? res.status(200).json(conv)
          : res.status(404).json({ error: 'Conversación no encontrada.' });
      }
      if (method === 'DELETE') {
        return warmConversations.delete(cid)
          ? res.status(204).end()
          : res.status(404).json({ error: 'Conversación no encontrada.' });
      }
    }

    // POST /api/chat
    if (method === 'POST' && subPath === '/chat') {
      const body = await parseJsonBody(req);
      const rawPregunta = typeof body?.pregunta === 'string' ? body.pregunta.trim() : '';
      if (!rawPregunta) {
        return res.status(400).json({ error: 'Debes escribir una pregunta antes de enviar.' });
      }

      const pregunta = rawPregunta.slice(0, 1000);
      const conversacionId = (typeof body?.conversacionId === 'string' && body.conversacionId.trim())
        ? body.conversacionId.trim()
        : crypto.randomBytes(6).toString('hex');

      const historialReciente = Array.isArray(body?.historialReciente)
        ? body.historialReciente
        : (warmConversations.get(conversacionId)?.mensajes || []);

      const ultimaPreguntaUsuario = [...historialReciente]
        .reverse()
        .find((m) => String(m?.rol).toLowerCase() === 'user')?.contenido || null;

      const fechaUtc = new Date().toISOString();

      if (engine.esSaludoOAyuda(pregunta)) {
        const saludoResp =
          '¡Hola! Soy el **Asistente Virtual del Estatuto Orgánico de la UASD**.\n\n' +
          'Puedo responder consultas fundamentadas exclusivamente en el texto oficial del Estatuto Orgánico sobre:\n' +
          '- Misión, visión, principios, fines y autonomía universitaria.\n' +
          '- Organismos de gobierno (Claustro Mayor, Claustro Menor, Consejo Universitario, Rectoría y Vicerrectorías).\n' +
          '- Facultades, Escuelas, Recintos, Centros y Subcentros.\n' +
          '- Derechos y deberes del personal docente y de los estudiantes, investigación, postgrado, extensión, bienestar y patrimonio.\n\n' +
          'Escribe tu pregunta o selecciona cualquiera de las **preguntas sugeridas** del panel.';

        saveWarmTurn(conversacionId, pregunta, saludoResp, 'Asistente Conversacional', [], fechaUtc);
        return res.status(200).json({
          conversacionId,
          respuesta: saludoResp,
          motorUsado: 'Asistente Conversacional',
          esFueraDeAlcance: false,
          fuentes: [],
          preguntasRelacionadas: engine.DESTACADAS.slice(0, 3),
          fechaUtc
        });
      }

      const hallazgos = engine.buscarRag(pregunta, 6, ultimaPreguntaUsuario);
      if (!engine.esConsultaRelevante(hallazgos)) {
        const fueraAlcanceResp =
          'No dispongo de información suficiente en el **Estatuto Orgánico de la UASD** para responder esa consulta, ' +
          'ya que el tema solicitado no se encuentra contemplado en dicho documento oficial.\n\n' +
          'Para evitar respuestas inventadas o ajenas al marco normativo institucional, te invito a reformular tu pregunta ' +
          'sobre la organización, autoridades, docentes, estudiantes, patrimonio o principios de la UASD, o a elegir una de las preguntas sugeridas.';

        saveWarmTurn(conversacionId, pregunta, fueraAlcanceResp, 'Control de Alcance RAG', [], fechaUtc);
        return res.status(200).json({
          conversacionId,
          respuesta: fueraAlcanceResp,
          motorUsado: 'Control de Alcance RAG',
          esFueraDeAlcance: true,
          fuentes: [],
          preguntasRelacionadas: engine.DESTACADAS.slice(0, 3),
          fechaUtc
        });
      }

      let respuestaTexto;
      let motorUsado;

      if ((process.env.GEMINI_API_KEY || '').trim()) {
        try {
          const aiRes = await engine.llamarGeminiAsync(pregunta, hallazgos, historialReciente);
          respuestaTexto = aiRes.respuesta;
          motorUsado = aiRes.motorUsado;
        } catch (err) {
          console.warn('Fallo al invocar Google Gemini; usando respaldo RAG local:', err?.message || err);
          respuestaTexto = engine.buildLocalRagAnswer(pregunta, hallazgos);
          motorUsado = 'Motor RAG Local (Respaldo)';
        }
      } else {
        respuestaTexto = engine.buildLocalRagAnswer(pregunta, hallazgos);
        motorUsado = 'Motor RAG Local (Estatuto UASD)';
      }

      const fuentes = hallazgos.map((h) => ({
        id: h.articulo.id,
        numeroArticulo: h.articulo.numeroArticulo,
        etiqueta: h.articulo.etiqueta,
        titulo: h.articulo.titulo,
        capitulo: h.articulo.capitulo,
        paginaInicio: h.articulo.paginaInicio,
        paginaFin: h.articulo.paginaFin,
        puntajeRelevancia: h.puntaje,
        fragmento: h.fragmentoDestacado
      }));

      saveWarmTurn(conversacionId, pregunta, respuestaTexto, motorUsado, fuentes, fechaUtc);

      return res.status(200).json({
        conversacionId,
        respuesta: respuestaTexto,
        motorUsado,
        esFueraDeAlcance: false,
        fuentes,
        preguntasRelacionadas: engine.sugerirRelacionadas(pregunta, 3),
        fechaUtc
      });
    }

    return res.status(404).json({ error: `Ruta no encontrada: ${subPath}` });
  } catch (err) {
    console.error('Error en función serverless /api/index:', err);
    return res.status(500).json({ error: 'Error interno al procesar la consulta.' });
  }
};
