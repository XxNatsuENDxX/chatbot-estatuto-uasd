/**
 * Renderizador seguro de Markdown ligero a HTML (con escape estricto contra XSS).
 */
function escapeHtml(text) {
    return String(text)
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}

function formatInline(escapedLine) {
    return escapedLine
        .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
        .replace(/(^|[^*])\*([^*]+?)\*(?!\*)/g, "$1<em>$2</em>")
        .replace(/(^|\s)_([^_]+?)_(?=\s|$|[.,;:])/g, "$1<em>$2</em>");
}

export function renderSafeMarkdown(rawText) {
    const escaped = escapeHtml(rawText || "");
    const lines = escaped.split(/\r?\n/);

    const html = [];
    let listType = null;

    const closeList = () => {
        if (listType) {
            html.push(`</${listType}>`);
            listType = null;
        }
    };

    const openList = (type) => {
        if (listType !== type) {
            closeList();
            html.push(`<${type}>`);
            listType = type;
        }
    };

    for (const rawLine of lines) {
        const line = rawLine.trim();
        if (!line) {
            closeList();
            continue;
        }

        if (line.startsWith("- ") || line.startsWith("* ") || line.startsWith("• ")) {
            openList("ul");
            html.push(`<li>${formatInline(line.slice(2))}</li>`);
            continue;
        }

        const orderedMatch = line.match(/^\d+\.\s+(.+)$/);
        if (orderedMatch) {
            openList("ol");
            html.push(`<li>${formatInline(orderedMatch[1])}</li>`);
            continue;
        }

        closeList();

        if (line.startsWith("### ")) {
            html.push(`<p><strong>${formatInline(line.slice(4))}</strong></p>`);
        } else if (line.startsWith("## ")) {
            html.push(`<p><strong>${formatInline(line.slice(3))}</strong></p>`);
        } else {
            html.push(`<p>${formatInline(line)}</p>`);
        }
    }

    closeList();
    return html.join("");
}
