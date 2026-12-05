import { api } from "./api.js";
import { createChatView } from "./components/chatView.js";
import { createSuggestedPanel } from "./components/suggestedPanel.js";
import { createHistorySidebar } from "./components/historySidebar.js";
import { createArticleModal } from "./components/articleModal.js";

const STORAGE_KEY = "uasd_chat_conversations_v1";
const THEME_MODE_KEY = "uasd_chat_theme_mode";

const SUN_ICON_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="4"/><path d="M12 2v2m0 16v2M4.93 4.93l1.41 1.41m11.32 11.32 1.41 1.41M2 12h2m16 0h2M4.93 19.07l1.41-1.41m11.32-11.32 1.41-1.41"/></svg>`;
const MOON_ICON_SVG = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z"/></svg>`;

const state = {
    conversacionId: null,
    isSending: false,
    conversations: [],
    persistenceMode: "sqlite"
};

const els = {
    historySidebar: document.getElementById("historySidebar"),
    suggestedPanel: document.getElementById("suggestedPanel"),
    drawerBackdrop: document.getElementById("drawerBackdrop"),
    toggleLeftDrawerBtn: document.getElementById("toggleLeftDrawerBtn"),
    closeLeftDrawerBtn: document.getElementById("closeLeftDrawerBtn"),
    toggleRightDrawerBtn: document.getElementById("toggleRightDrawerBtn"),
    closeRightDrawerBtn: document.getElementById("closeRightDrawerBtn"),
    newChatBtn: document.getElementById("newChatBtn"),
    openExplorerBtn: document.getElementById("openExplorerBtn"),
    historyList: document.getElementById("historyList"),
    kbStatsLabel: document.getElementById("kbStatsLabel"),
    engineBadgeText: document.getElementById("engineBadgeText"),
    themeToggleBtn: document.getElementById("themeToggleBtn"),
    errorBanner: document.getElementById("errorBanner"),
    errorBannerText: document.getElementById("errorBannerText"),
    dismissErrorBtn: document.getElementById("dismissErrorBtn"),
    chatContainer: document.getElementById("chatContainer"),
    welcomeView: document.getElementById("welcomeView"),
    featuredQuestionsGrid: document.getElementById("featuredQuestionsGrid"),
    messagesList: document.getElementById("messagesList"),
    chatForm: document.getElementById("chatForm"),
    composerInputWrap: document.getElementById("composerInputWrap"),
    questionInput: document.getElementById("questionInput"),
    sendBtn: document.getElementById("sendBtn"),
    suggestedFilterInput: document.getElementById("suggestedFilterInput"),
    suggestedCountBadge: document.getElementById("suggestedCountBadge"),
    suggestedCategoriesList: document.getElementById("suggestedCategoriesList"),
    articleModal: document.getElementById("articleModal"),
    modalTitle: document.getElementById("modalTitle"),
    modalSubtitle: document.getElementById("modalSubtitle"),
    modalExplorerBar: document.getElementById("modalExplorerBar"),
    explorerSearchInput: document.getElementById("explorerSearchInput"),
    explorerSearchBtn: document.getElementById("explorerSearchBtn"),
    modalBody: document.getElementById("modalBody"),
    modalAskAboutBtn: document.getElementById("modalAskAboutBtn"),
    closeModalBtn: document.getElementById("closeModalBtn"),
    openDevInfoBtn: document.getElementById("openDevInfoBtn"),
    topbarDevInfoBtn: document.getElementById("topbarDevInfoBtn"),
    welcomeDevInfoBtn: document.getElementById("welcomeDevInfoBtn"),
    devInfoModal: document.getElementById("devInfoModal"),
    closeDevModalBtn: document.getElementById("closeDevModalBtn"),
    devModalOkBtn: document.getElementById("devModalOkBtn")
};

function showError(msg) {
    els.errorBannerText.textContent = msg;
    els.errorBanner.hidden = false;
}

function hideError() {
    els.errorBanner.hidden = true;
}

function closeDrawers() {
    els.historySidebar.classList.remove("open");
    els.suggestedPanel.classList.remove("open");
    els.drawerBackdrop.hidden = true;
}

function openDrawer(panel) {
    closeDrawers();
    panel.classList.add("open");
    els.drawerBackdrop.hidden = false;
}

function openDevModal() {
    closeDrawers();
    els.devInfoModal.hidden = false;
    els.closeDevModalBtn.focus();
}

function closeDevModal() {
    els.devInfoModal.hidden = true;
}

const articleModal = createArticleModal({
    modalOverlay: els.articleModal,
    modalTitle: els.modalTitle,
    modalSubtitle: els.modalSubtitle,
    modalExplorerBar: els.modalExplorerBar,
    explorerInput: els.explorerSearchInput,
    explorerBtn: els.explorerSearchBtn,
    modalBody: els.modalBody,
    askAboutBtn: els.modalAskAboutBtn,
    closeBtn: els.closeModalBtn,
    onAskQuestion: (q) => sendQuestion(q)
});

const chatView = createChatView({
    chatContainer: els.chatContainer,
    welcomeView: els.welcomeView,
    featuredGrid: els.featuredQuestionsGrid,
    messagesList: els.messagesList,
    onAskQuestion: (q) => sendQuestion(q),
    onOpenArticle: (id) => articleModal.openArticle(id)
});

const suggestedPanel = createSuggestedPanel({
    container: els.suggestedCategoriesList,
    filterInput: els.suggestedFilterInput,
    countBadge: els.suggestedCountBadge,
    onSelectQuestion: (q) => {
        closeDrawers();
        sendQuestion(q);
    }
});

const historySidebar = createHistorySidebar({
    listContainer: els.historyList,
    onSelectConversation: async (id) => {
        closeDrawers();
        await loadConversation(id);
    },
    onDeleteConversation: async (id) => {
        try {
            if (state.persistenceMode === "cliente") {
                deleteLocalConversation(id);
            } else {
                await api.deleteConversation(id);
            }
            if (state.conversacionId === id) {
                startNewConversation();
            }
            await refreshHistory();
        } catch (err) {
            showError(err.message);
        }
    }
});

function readLocalConversationsMap() {
    try {
        const raw = localStorage.getItem(STORAGE_KEY);
        return raw ? JSON.parse(raw) : {};
    } catch {
        return {};
    }
}

function writeLocalConversationsMap(map) {
    try {
        localStorage.setItem(STORAGE_KEY, JSON.stringify(map));
    } catch {
        // Ignorar errores de cuota de almacenamiento
    }
}

function saveLocalTurn(conversacionId, pregunta, chatResponse) {
    const map = readLocalConversationsMap();
    const now = chatResponse.fechaUtc || new Date().toISOString();
    const existing = map[conversacionId] || {
        id: conversacionId,
        titulo: pregunta.length <= 64 ? pregunta : `${pregunta.slice(0, 61).trimEnd()}...`,
        fechaCreacionUtc: now,
        fechaActualizacionUtc: now,
        mensajes: []
    };

    existing.fechaActualizacionUtc = now;
    existing.mensajes.push({
        id: Date.now(),
        rol: "user",
        contenido: pregunta,
        motorUsado: null,
        fuentes: [],
        fechaUtc: now
    });
    existing.mensajes.push({
        id: Date.now() + 1,
        rol: "assistant",
        contenido: chatResponse.respuesta,
        motorUsado: chatResponse.motorUsado,
        fuentes: chatResponse.fuentes || [],
        fechaUtc: now
    });

    map[conversacionId] = existing;
    writeLocalConversationsMap(map);
}

function deleteLocalConversation(id) {
    const map = readLocalConversationsMap();
    delete map[id];
    writeLocalConversationsMap(map);
}

function getRecentLocalTurns(conversacionId) {
    if (!conversacionId || state.persistenceMode !== "cliente") {
        return null;
    }

    const map = readLocalConversationsMap();
    const conv = map[conversacionId];
    if (!conv || !Array.isArray(conv.mensajes)) {
        return null;
    }

    return conv.mensajes.slice(-6).map((m) => ({
        rol: m.rol,
        contenido: m.contenido
    }));
}

async function refreshHistory() {
    try {
        if (state.persistenceMode === "cliente") {
            const map = readLocalConversationsMap();
            state.conversations = Object.values(map)
                .map((c) => ({
                    id: c.id,
                    titulo: c.titulo,
                    fechaCreacionUtc: c.fechaCreacionUtc,
                    fechaActualizacionUtc: c.fechaActualizacionUtc,
                    totalMensajes: (c.mensajes || []).length
                }))
                .sort((a, b) => new Date(b.fechaActualizacionUtc) - new Date(a.fechaActualizacionUtc))
                .slice(0, 30);
        } else {
            state.conversations = await api.listConversations();
        }
        historySidebar.render(state.conversations, state.conversacionId);
    } catch {
        // Silencioso en recarga de barra lateral
    }
}

async function loadConversation(id) {
    hideError();
    try {
        const detalle = state.persistenceMode === "cliente"
            ? readLocalConversationsMap()[id]
            : await api.getConversation(id);
        if (!detalle) {
            throw new Error("Conversación no encontrada.");
        }
        state.conversacionId = detalle.id;
        chatView.loadMessages(detalle.mensajes);
        historySidebar.render(state.conversations, state.conversacionId);
    } catch (err) {
        showError(err.message);
    }
}

function startNewConversation() {
    hideError();
    state.conversacionId = null;
    chatView.showWelcome();
    historySidebar.render(state.conversations, null);
    els.questionInput.focus();
}

async function sendQuestion(rawQuestion) {
    const pregunta = (rawQuestion ?? els.questionInput.value).trim();
    if (!pregunta || state.isSending) return;

    hideError();
    state.isSending = true;
    els.sendBtn.disabled = true;

    if (!rawQuestion) {
        els.questionInput.value = "";
        autoResizeTextarea();
    }

    chatView.appendMessage({ rol: "user", contenido: pregunta });
    chatView.showTypingIndicator();

    try {
        const historialReciente = getRecentLocalTurns(state.conversacionId);
        const res = await api.sendMessage(pregunta, state.conversacionId, historialReciente);
        chatView.removeTypingIndicator();

        state.conversacionId = res.conversacionId;
        if (state.persistenceMode === "cliente") {
            saveLocalTurn(state.conversacionId, pregunta, res);
        }
        chatView.appendMessage({
            rol: "assistant",
            contenido: res.respuesta,
            motorUsado: res.motorUsado,
            esFueraDeAlcance: res.esFueraDeAlcance,
            fuentes: res.fuentes,
            preguntasRelacionadas: res.preguntasRelacionadas
        });

        await refreshHistory();
    } catch (err) {
        chatView.removeTypingIndicator();
        showError(err.message || "No fue posible obtener respuesta. Inténtalo nuevamente.");
    } finally {
        state.isSending = false;
        els.sendBtn.disabled = false;
        els.questionInput.focus();
    }
}

function autoResizeTextarea() {
    const hasValue = els.questionInput.value.length > 0;
    els.composerInputWrap.classList.toggle("has-value", hasValue);
    if (!hasValue) {
        els.questionInput.style.height = "";
        return;
    }
    els.questionInput.style.height = "auto";
    els.questionInput.style.height = `${Math.min(els.questionInput.scrollHeight, 140)}px`;
}

function initTheme() {
    try {
        localStorage.removeItem("uasd_chat_theme");
    } catch {
        // Ignorar errores de acceso a localStorage
    }

    const colorSchemeQuery = window.matchMedia
        ? window.matchMedia("(prefers-color-scheme: dark)")
        : null;
    const themeColorMeta = document.getElementById("themeColorMeta");

    const getSystemTheme = () => (colorSchemeQuery && colorSchemeQuery.matches ? "dark" : "light");

    const getStoredThemeMode = () => {
        try {
            const stored = localStorage.getItem(THEME_MODE_KEY);
            return stored === "light" || stored === "dark" ? stored : "system";
        } catch {
            return "system";
        }
    };

    const saveThemeMode = (mode) => {
        try {
            if (mode === "system") {
                localStorage.removeItem(THEME_MODE_KEY);
            } else {
                localStorage.setItem(THEME_MODE_KEY, mode);
            }
        } catch {
            // Ignorar errores de cuota de almacenamiento
        }
    };

    let currentMode = getStoredThemeMode();

    const applyTheme = (mode) => {
        const effective = mode === "system" ? getSystemTheme() : mode;
        const root = document.documentElement;
        root.setAttribute("data-theme", effective);
        root.setAttribute("data-theme-mode", mode);

        if (themeColorMeta) {
            themeColorMeta.setAttribute("content", effective === "dark" ? "#070d1a" : "#e7f0ff");
        }

        const isDark = effective === "dark";
        const actionLabel = isDark ? "Cambiar a tema claro" : "Cambiar a tema oscuro";
        const modeHint = mode === "system" ? "Tema automático según el dispositivo" : "Tema manual";
        els.themeToggleBtn.innerHTML = isDark ? SUN_ICON_SVG : MOON_ICON_SVG;
        els.themeToggleBtn.setAttribute("aria-pressed", String(isDark));
        els.themeToggleBtn.setAttribute("aria-label", `${actionLabel} (${modeHint})`);
        els.themeToggleBtn.setAttribute("title", `${actionLabel} · ${modeHint}`);
    };

    const animateThemeButton = () => {
        els.themeToggleBtn.classList.remove("is-switching");
        void els.themeToggleBtn.offsetWidth;
        els.themeToggleBtn.classList.add("is-switching");
        els.themeToggleBtn.addEventListener("animationend", () => {
            els.themeToggleBtn.classList.remove("is-switching");
        }, { once: true });
    };

    applyTheme(currentMode);

    if (typeof window.requestAnimationFrame === "function") {
        window.requestAnimationFrame(() => {
            window.requestAnimationFrame(() => {
                document.documentElement.classList.add("theme-transitions");
            });
        });
    } else {
        document.documentElement.classList.add("theme-transitions");
    }

    const handleSystemThemeChange = () => {
        currentMode = "system";
        saveThemeMode("system");
        applyTheme("system");
        animateThemeButton();
    };

    if (colorSchemeQuery) {
        if (typeof colorSchemeQuery.addEventListener === "function") {
            colorSchemeQuery.addEventListener("change", handleSystemThemeChange);
        } else if (typeof colorSchemeQuery.addListener === "function") {
            colorSchemeQuery.addListener(handleSystemThemeChange);
        }
    }

    window.addEventListener("storage", (e) => {
        if (e.key === THEME_MODE_KEY) {
            currentMode = getStoredThemeMode();
            applyTheme(currentMode);
        }
    });

    els.themeToggleBtn.addEventListener("click", () => {
        const systemTheme = getSystemTheme();
        let nextMode;

        if (currentMode === "system") {
            nextMode = systemTheme === "dark" ? "light" : "dark";
        } else if (currentMode !== systemTheme) {
            nextMode = "system";
        } else {
            nextMode = systemTheme === "dark" ? "light" : "dark";
        }

        currentMode = nextMode;
        saveThemeMode(nextMode);
        applyTheme(nextMode);
        animateThemeButton();
    });
}

function bindEvents() {
    els.chatForm.addEventListener("submit", (e) => {
        e.preventDefault();
        sendQuestion();
    });

    els.questionInput.addEventListener("input", autoResizeTextarea);
    els.questionInput.addEventListener("keydown", (e) => {
        if (e.key === "Enter" && !e.shiftKey) {
            e.preventDefault();
            sendQuestion();
        }
    });

    els.newChatBtn.addEventListener("click", () => {
        closeDrawers();
        startNewConversation();
    });

    els.openExplorerBtn.addEventListener("click", () => {
        closeDrawers();
        articleModal.openExplorer();
    });

    els.dismissErrorBtn.addEventListener("click", hideError);

    els.toggleLeftDrawerBtn.addEventListener("click", () => openDrawer(els.historySidebar));
    els.closeLeftDrawerBtn.addEventListener("click", closeDrawers);
    els.toggleRightDrawerBtn.addEventListener("click", () => openDrawer(els.suggestedPanel));
    els.closeRightDrawerBtn.addEventListener("click", closeDrawers);
    els.drawerBackdrop.addEventListener("click", closeDrawers);

    els.openDevInfoBtn.addEventListener("click", openDevModal);
    els.topbarDevInfoBtn.addEventListener("click", openDevModal);
    els.welcomeDevInfoBtn.addEventListener("click", openDevModal);
    els.closeDevModalBtn.addEventListener("click", closeDevModal);
    els.devModalOkBtn.addEventListener("click", closeDevModal);
    els.devInfoModal.addEventListener("click", (e) => {
        if (e.target === els.devInfoModal) {
            closeDevModal();
        }
    });

    document.addEventListener("keydown", (e) => {
        if (e.key !== "Escape") return;
        if (!els.devInfoModal.hidden) {
            closeDevModal();
            return;
        }
        if (els.articleModal.hidden) {
            if (els.historySidebar.classList.contains("open") || els.suggestedPanel.classList.contains("open")) {
                closeDrawers();
            }
        }
    });

    if (window.matchMedia) {
        const desktopQuery = window.matchMedia("(min-width: 1221px)");
        const handleDesktopViewport = (e) => {
            if (e.matches) {
                closeDrawers();
            }
        };
        if (typeof desktopQuery.addEventListener === "function") {
            desktopQuery.addEventListener("change", handleDesktopViewport);
        } else if (typeof desktopQuery.addListener === "function") {
            desktopQuery.addListener(handleDesktopViewport);
        }
    }
}

async function bootstrap() {
    initTheme();
    bindEvents();
    autoResizeTextarea();

    try {
        const [health, suggested] = await Promise.all([
            api.getHealth(),
            api.getSuggestedQuestions()
        ]);

        state.persistenceMode = health.persistencia === "cliente" ? "cliente" : "sqlite";
        els.engineBadgeText.textContent = health.motorActivo;
        els.kbStatsLabel.textContent =
            `${health.totalArticulos} artículos · ${health.totalGlosario} términos · ${health.totalPaginas} págs.`;

        chatView.renderFeaturedQuestions(suggested.destacadas);
        suggestedPanel.setCatalog(suggested);
    } catch (err) {
        els.engineBadgeText.textContent = "Sin conexión";
        showError(`Error al inicializar la aplicación: ${err.message}`);
    }

    await refreshHistory();
}

bootstrap();
