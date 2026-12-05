/**
 * Componente de la barra lateral izquierda para gestionar el historial de conversaciones.
 */
export function createHistorySidebar({
    listContainer,
    onSelectConversation,
    onDeleteConversation
}) {
    function formatRelativeDate(isoDate) {
        try {
            const d = new Date(isoDate);
            return d.toLocaleDateString("es-DO", {
                day: "2-digit",
                month: "short",
                hour: "2-digit",
                minute: "2-digit"
            });
        } catch {
            return "";
        }
    }

    function render(conversations, activeConversationId) {
        listContainer.innerHTML = "";

        if (!conversations || conversations.length === 0) {
            const p = document.createElement("p");
            p.className = "empty-hint";
            p.textContent = "Tus consultas aparecerán aquí.";
            listContainer.appendChild(p);
            return;
        }

        for (const conv of conversations) {
            const row = document.createElement("div");
            row.className = "history-item";
            row.setAttribute("role", "listitem");
            if (conv.id === activeConversationId) {
                row.classList.add("active");
            }

            const mainBtn = document.createElement("button");
            mainBtn.type = "button";
            mainBtn.style.cssText = "all:unset;cursor:pointer;min-width:0;flex:1;display:block;";

            const title = document.createElement("span");
            title.className = "history-item-title";
            title.textContent = conv.titulo;

            const meta = document.createElement("span");
            meta.className = "history-item-meta";
            meta.textContent = `${conv.totalMensajes} mensajes · ${formatRelativeDate(conv.fechaActualizacionUtc)}`;

            mainBtn.append(title, meta);
            mainBtn.addEventListener("click", () => onSelectConversation(conv.id));

            const delBtn = document.createElement("button");
            delBtn.type = "button";
            delBtn.className = "history-delete-btn";
            delBtn.textContent = "🗑";
            delBtn.title = "Eliminar conversación";
            delBtn.setAttribute("aria-label", `Eliminar conversación ${conv.titulo}`);
            delBtn.addEventListener("click", (e) => {
                e.stopPropagation();
                onDeleteConversation(conv.id);
            });

            row.append(mainBtn, delBtn);
            listContainer.appendChild(row);
        }
    }

    return { render };
}
