/**
 * Cliente HTTP centralizado para comunicarse con los endpoints REST del chatbot.
 */
async function requestJson(url, options = {}) {
    const response = await fetch(url, {
        headers: {
            "Content-Type": "application/json",
            ...(options.headers || {})
        },
        ...options
    });

    if (response.status === 204) {
        return null;
    }

    const contentType = response.headers.get("content-type") || "";
    const data = contentType.includes("application/json")
        ? await response.json()
        : null;

    if (!response.ok) {
        const message = data?.error || `Error HTTP ${response.status} al consultar el servidor.`;
        throw new Error(message);
    }

    return data;
}

export const api = {
    getHealth: () => requestJson("/api/health"),

    getSuggestedQuestions: () => requestJson("/api/preguntas-sugeridas"),

    sendMessage: (pregunta, conversacionId = null, historialReciente = null) =>
        requestJson("/api/chat", {
            method: "POST",
            body: JSON.stringify({ pregunta, conversacionId, historialReciente })
        }),

    listConversations: () => requestJson("/api/conversaciones"),

    getConversation: (id) => requestJson(`/api/conversaciones/${encodeURIComponent(id)}`),

    deleteConversation: (id) =>
        requestJson(`/api/conversaciones/${encodeURIComponent(id)}`, {
            method: "DELETE"
        }),

    getStatuteSummary: () => requestJson("/api/estatuto/resumen"),

    searchStatute: (query, limite = 10) =>
        requestJson(`/api/estatuto/buscar?q=${encodeURIComponent(query)}&limite=${limite}`),

    getArticle: (idOrNumber) =>
        requestJson(`/api/estatuto/articulo/${encodeURIComponent(idOrNumber)}`)
};
