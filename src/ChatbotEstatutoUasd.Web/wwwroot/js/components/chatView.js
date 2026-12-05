import { renderSafeMarkdown } from "../markdown.js";

/**
 * Componente encargado de renderizar el área de conversación, pantalla de bienvenida,
 * citas interactivas y preguntas de seguimiento.
 */
export function createChatView({
    chatContainer,
    welcomeView,
    featuredGrid,
    messagesList,
    onAskQuestion,
    onOpenArticle
}) {
    let loadingRow = null;

    function renderFeaturedQuestions(destacadas) {
        featuredGrid.innerHTML = "";
        destacadas.forEach((pregunta, index) => {
            const btn = document.createElement("button");
            btn.type = "button";
            btn.className = "featured-card";
            btn.style.setProperty("--stagger-index", String(index));

            const label = document.createElement("span");
            label.textContent = pregunta;

            const arrow = document.createElement("span");
            arrow.className = "featured-card-arrow";
            arrow.textContent = "→";

            btn.append(label, arrow);
            btn.addEventListener("click", () => onAskQuestion(pregunta));
            featuredGrid.appendChild(btn);
        });
    }

    function showWelcome() {
        messagesList.innerHTML = "";
        messagesList.hidden = true;
        welcomeView.hidden = false;
    }

    function appendMessage({
        rol,
        contenido,
        motorUsado = null,
        esFueraDeAlcance = false,
        fuentes = [],
        preguntasRelacionadas = []
    }) {
        welcomeView.hidden = true;
        messagesList.hidden = false;

        const row = document.createElement("article");
        row.className = `message-row ${rol === "user" ? "user" : "assistant"}`;

        const avatar = document.createElement("div");
        avatar.className = "msg-avatar";
        if (rol === "user") {
            avatar.textContent = "TÚ";
        } else {
            const img = document.createElement("img");
            img.src = "/img/uasd-escudo.svg";
            img.alt = "UASD";
            img.className = "msg-avatar-img";
            avatar.appendChild(img);
        }

        const bubble = document.createElement("div");
        bubble.className = "msg-bubble";
        if (esFueraDeAlcance) {
            bubble.classList.add("out-of-scope");
        }

        const body = document.createElement("div");
        body.className = "msg-content";
        if (rol === "user") {
            const p = document.createElement("p");
            p.textContent = contenido;
            body.appendChild(p);
        } else {
            body.innerHTML = renderSafeMarkdown(contenido);
        }
        bubble.appendChild(body);

        if (rol !== "user") {
            if (Array.isArray(fuentes) && fuentes.length > 0) {
                const sourcesStrip = document.createElement("div");
                sourcesStrip.className = "sources-strip";

                fuentes.slice(0, 4).forEach((src, idx) => {
                    const chip = document.createElement("button");
                    chip.type = "button";
                    chip.className = "source-chip";
                    chip.style.setProperty("--stagger-index", String(idx));
                    chip.textContent = `${src.etiqueta} · Pág. ${src.paginaInicio}`;
                    chip.title = `${src.capitulo} — Clic para leer el texto oficial completo`;
                    chip.addEventListener("click", () => onOpenArticle(src.id));
                    sourcesStrip.appendChild(chip);
                });
                bubble.appendChild(sourcesStrip);
            }

            if (Array.isArray(preguntasRelacionadas) && preguntasRelacionadas.length > 0) {
                const followStrip = document.createElement("div");
                followStrip.className = "followup-strip";

                preguntasRelacionadas.forEach((rel, idx) => {
                    const chip = document.createElement("button");
                    chip.type = "button";
                    chip.className = "followup-chip";
                    chip.style.setProperty("--stagger-index", String(idx));
                    chip.textContent = rel;
                    chip.addEventListener("click", () => onAskQuestion(rel));
                    followStrip.appendChild(chip);
                });
                bubble.appendChild(followStrip);
            }

            const meta = document.createElement("div");
            meta.className = "msg-meta";

            const engineLabel = document.createElement("span");
            engineLabel.textContent = motorUsado || "Estatuto Orgánico UASD";

            const copyBtn = document.createElement("button");
            copyBtn.type = "button";
            copyBtn.className = "copy-btn";
            copyBtn.textContent = "Copiar";
            copyBtn.addEventListener("click", async () => {
                try {
                    await navigator.clipboard.writeText(contenido);
                    copyBtn.textContent = "¡Copiado!";
                    setTimeout(() => {
                        copyBtn.textContent = "Copiar";
                    }, 1500);
                } catch {
                    copyBtn.textContent = "No disponible";
                }
            });

            meta.append(engineLabel, copyBtn);
            bubble.appendChild(meta);
        }

        row.append(avatar, bubble);
        messagesList.appendChild(row);
        scrollToBottom();
    }

    function showTypingIndicator() {
        removeTypingIndicator();
        welcomeView.hidden = true;
        messagesList.hidden = false;

        loadingRow = document.createElement("div");
        loadingRow.className = "message-row assistant is-typing";

        const avatar = document.createElement("div");
        avatar.className = "msg-avatar";
        const img = document.createElement("img");
        img.src = "/img/uasd-escudo.svg";
        img.alt = "UASD";
        img.className = "msg-avatar-img";
        avatar.appendChild(img);

        const bubble = document.createElement("div");
        bubble.className = "msg-bubble";
        bubble.innerHTML = `
            <div class="typing-indicator">
                <span>Consultando el Estatuto Orgánico de la UASD</span>
                <span class="typing-dots" aria-hidden="true"><span></span><span></span><span></span></span>
            </div>
        `;

        loadingRow.append(avatar, bubble);
        messagesList.appendChild(loadingRow);
        scrollToBottom();
    }

    function removeTypingIndicator() {
        if (loadingRow) {
            loadingRow.remove();
            loadingRow = null;
        }
    }

    function loadMessages(mensajes) {
        messagesList.innerHTML = "";
        if (!mensajes || mensajes.length === 0) {
            showWelcome();
            return;
        }

        for (const msg of mensajes) {
            appendMessage({
                rol: msg.rol,
                contenido: msg.contenido,
                motorUsado: msg.motorUsado,
                fuentes: msg.fuentes || []
            });
        }
    }

    function scrollToBottom() {
        chatContainer.scrollTop = chatContainer.scrollHeight;
    }

    return {
        renderFeaturedQuestions,
        showWelcome,
        appendMessage,
        showTypingIndicator,
        removeTypingIndicator,
        loadMessages
    };
}
