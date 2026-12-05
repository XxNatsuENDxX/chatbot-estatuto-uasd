/**
 * Componente del panel lateral derecho con las 35 preguntas sugeridas por categoría
 * y filtrado instantáneo en el cliente.
 */
export function createSuggestedPanel({
    container,
    filterInput,
    countBadge,
    onSelectQuestion
}) {
    let catalog = null;

    function normalizeForSearch(text) {
        return text
            .toLowerCase()
            .normalize("NFD")
            .replace(/[\u0300-\u036f]/g, "");
    }

    function render(filterText = "") {
        if (!catalog) return;

        const normFilter = normalizeForSearch(filterText.trim());
        container.innerHTML = "";
        let visibleTotal = 0;

        for (const cat of catalog.categorias) {
            const filtradas = normFilter
                ? cat.preguntas.filter((p) => normalizeForSearch(p).includes(normFilter))
                : cat.preguntas;

            if (filtradas.length === 0) continue;
            visibleTotal += filtradas.length;

            const details = document.createElement("details");
            details.className = "category-group";
            details.open = true;

            const summary = document.createElement("summary");
            const titleSpan = document.createElement("span");
            titleSpan.textContent = cat.nombre;

            const countSpan = document.createElement("span");
            countSpan.className = "category-count";
            countSpan.textContent = String(filtradas.length);

            summary.append(titleSpan, countSpan);

            const qList = document.createElement("div");
            qList.className = "category-questions";

            for (const q of filtradas) {
                const btn = document.createElement("button");
                btn.type = "button";
                btn.className = "suggested-q-btn";
                btn.textContent = q;
                btn.addEventListener("click", () => onSelectQuestion(q));
                qList.appendChild(btn);
            }

            details.append(summary, qList);
            container.appendChild(details);
        }

        if (visibleTotal === 0) {
            const empty = document.createElement("p");
            empty.className = "empty-hint";
            empty.textContent = "No hay preguntas sugeridas que coincidan con tu filtro.";
            container.appendChild(empty);
        }

        countBadge.textContent = normFilter
            ? `${visibleTotal} de ${catalog.totalPreguntas} preguntas`
            : `${catalog.totalPreguntas} temas del Estatuto`;
    }

    filterInput.addEventListener("input", () => render(filterInput.value));

    return {
        setCatalog(data) {
            catalog = data;
            render(filterInput.value);
        }
    };
}
