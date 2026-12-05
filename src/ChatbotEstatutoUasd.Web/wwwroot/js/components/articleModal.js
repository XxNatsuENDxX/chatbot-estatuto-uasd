import { api } from "../api.js";

/**
 * Modal multipropósito:
 * 1) Visor del texto oficial completo de un Artículo o término del Glosario citado.
 * 2) Explorador / buscador directo del Estatuto Orgánico de la UASD.
 */
export function createArticleModal({
    modalOverlay,
    modalTitle,
    modalSubtitle,
    modalExplorerBar,
    explorerInput,
    explorerBtn,
    modalBody,
    askAboutBtn,
    closeBtn,
    onAskQuestion
}) {
    let currentArticleLabel = null;

    function close() {
        modalOverlay.hidden = true;
        currentArticleLabel = null;
    }

    async function openArticle(idOrNumber) {
        modalExplorerBar.hidden = true;
        askAboutBtn.hidden = true;
        modalSubtitle.textContent = "Cargando referencia oficial...";
        modalTitle.textContent = "Estatuto Orgánico de la UASD";
        modalBody.textContent = "Consultando artículo...";
        modalOverlay.hidden = false;

        try {
            const art = await api.getArticle(idOrNumber);
            modalSubtitle.textContent = `${art.titulo} · ${art.capitulo} · Pág. ${art.paginaInicio}`;
            modalTitle.textContent = art.etiqueta;
            modalBody.textContent = art.texto;

            currentArticleLabel = art.numeroArticulo
                ? `¿Qué establece el Artículo ${art.numeroArticulo} del Estatuto Orgánico?`
                : `¿Qué significa ${art.etiqueta} en el Estatuto Orgánico?`;
            askAboutBtn.hidden = false;
        } catch (err) {
            modalSubtitle.textContent = "Referencia no disponible";
            modalBody.textContent = err.message;
        }
    }

    async function openExplorer() {
        modalExplorerBar.hidden = false;
        askAboutBtn.hidden = true;
        modalSubtitle.textContent = "Buscador semántico del documento oficial";
        modalTitle.textContent = "Explorar Estatuto Orgánico de la UASD";
        modalBody.innerHTML = "";
        modalOverlay.hidden = false;
        explorerInput.value = "";
        explorerInput.focus();

        try {
            const resumen = await api.getStatuteSummary();
            const intro = document.createElement("div");
            intro.style.whiteSpace = "normal";
            intro.innerHTML = `<p style="margin-top:0"><strong>Índice temático (${resumen.totalPaginas} páginas · ${resumen.totalArticulos} artículos y definiciones):</strong></p>`;

            for (const tit of resumen.titulos) {
                const card = document.createElement("div");
                card.className = "explorer-result-card";
                const h4 = document.createElement("h4");
                h4.textContent = `${tit.nombre} (Pág. ${tit.paginaInicio})`;
                const p = document.createElement("p");
                p.textContent = `${tit.cantidadArticulos} entradas · ${(tit.capitulos || []).join(" | ") || "Glosario oficial"}`;
                card.append(h4, p);
                card.addEventListener("click", () => {
                    explorerInput.value = tit.nombre;
                    runExplorerSearch();
                });
                intro.appendChild(card);
            }

            modalBody.appendChild(intro);
        } catch (err) {
            modalBody.textContent = err.message;
        }
    }

    async function runExplorerSearch() {
        const q = explorerInput.value.trim();
        if (!q) return;

        modalBody.textContent = "Buscando en el Estatuto Orgánico...";
        try {
            const data = await api.searchStatute(q, 10);
            modalBody.innerHTML = "";
            if (!data.resultados || data.resultados.length === 0) {
                modalBody.textContent = `No se encontraron artículos coincidentes con "${q}".`;
                return;
            }

            for (const item of data.resultados) {
                const card = document.createElement("div");
                card.className = "explorer-result-card";

                const h4 = document.createElement("h4");
                h4.textContent = `${item.etiqueta} — ${item.capitulo} (Pág. ${item.paginaInicio})`;

                const p = document.createElement("p");
                p.textContent = item.fragmentoDestacado;

                card.append(h4, p);
                card.addEventListener("click", () => openArticle(item.id));
                modalBody.appendChild(card);
            }
        } catch (err) {
            modalBody.textContent = err.message;
        }
    }

    closeBtn.addEventListener("click", close);
    modalOverlay.addEventListener("click", (e) => {
        if (e.target === modalOverlay) close();
    });
    document.addEventListener("keydown", (e) => {
        if (e.key === "Escape" && !modalOverlay.hidden) close();
    });

    explorerBtn.addEventListener("click", runExplorerSearch);
    explorerInput.addEventListener("keydown", (e) => {
        if (e.key === "Enter") {
            e.preventDefault();
            runExplorerSearch();
        }
    });

    askAboutBtn.addEventListener("click", () => {
        if (currentArticleLabel) {
            const q = currentArticleLabel;
            close();
            onAskQuestion(q);
        }
    });

    return {
        openArticle,
        openExplorer
    };
}
