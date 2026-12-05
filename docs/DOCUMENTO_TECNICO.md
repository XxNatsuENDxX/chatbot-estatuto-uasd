# Documento Técnico: Chatbot Web Inteligente para Consulta del Estatuto Orgánico de la UASD

**Asignatura:** Laboratorio de Lenguaje de Programación III – Web  
**Documento Base Oficial:** Estatuto Orgánico de la Universidad Autónoma de Santo Domingo (UASD)  
**Fuente Oficial:** <https://postgrado.uasd.edu.do/wp-content/uploads/2024/06/ESTATUTO-ORGANICO-UASD.pdf>

---

## 1. Introducción y Propósito del Sistema

El presente proyecto implementa una aplicación web conversacional diseñada para facilitar la consulta rápida, precisa e interactiva del **Estatuto Orgánico de la UASD**. Debido a que el documento oficial supera las 110 páginas de disposiciones normativas y definiciones institucionales, los estudiantes, docentes y servidores universitarios suelen requerir búsquedas extensas para encontrar un artículo específico.

Este sistema resuelve dicha necesidad combinando **búsqueda inteligente sobre el documento oficial (RAG — Retrieval-Augmented Generation)** con **modelos de lenguaje de Inteligencia Artificial**, garantizando respuestas claras, breves, coherentes, con citas verificables y estrictamente apegadas al texto estatutario.

---

## 2. Tecnologías Utilizadas

| Capa | Tecnología | Justificación Técnica |
| :--- | :--- | :--- |
| **Backend / API REST** | **C# (.NET 10 / ASP.NET Core Minimal API)** | Alto rendimiento, tipado fuerte, inyección de dependencias nativa y endpoints REST ligeros. |
| **Extracción de PDF** | **C# Puro (`ZLibStream` + Parser PDF 1.4 / `/ToUnicode`)** | Extrae directamente las 113 páginas del PDF oficial sin depender de binarios externos, preservando tildes, eñes y numeración de páginas. |
| **NLP y Recuperación** | **Motor BM25 + Procesamiento de Lenguaje Natural en Español** | Normalización Unicode, filtrado de stopwords, stemming ligero y expansión semántica universitaria para localizar los artículos exactos. |
| **Inteligencia Artificial** | **Google Gemini API (`gemini-3.5-flash`)** + soporte **OpenAI / Groq** + **Motor RAG Local** | Permite generación conversacional en lenguaje natural restringida al contexto recuperado, con respaldo local automático si no hay clave API o falla la red. |
| **Persistencia** | **SQLite (`Microsoft.Data.Sqlite`)** | Base de datos relacional embebida, sin servidor adicional, para guardar conversaciones, mensajes y citas de artículos. |
| **Frontend** | **HTML5, CSS3 Responsivo y JavaScript Modular (ES Modules)** | Interfaz accesible, rápida y adaptable a escritorio, tabletas y teléfonos móviles sin librerías pesadas. |
| **Pruebas** | **xUnit (`ChatbotEstatutoUasd.Tests`)** | Validación automatizada de la extracción del PDF, las 35 preguntas sugeridas, el rechazo de consultas fuera de alcance y el historial SQLite. |

---

## 3. Arquitectura del Sistema

El sistema sigue una arquitectura modular por capas separando presentación, endpoints HTTP, orquestación conversacional, recuperación documental (RAG), proveedores de IA y persistencia de datos.

```mermaid
flowchart LR
    U["Usuario (Web / Móvil)"] -->|Pregunta en lenguaje natural| UI["Frontend HTML5 + CSS3 + JS"]
    UI -->|POST /api/chat| API["ASP.NET Core Minimal API"]
    API --> ORCH["ChatbotOrchestratorService"]
    ORCH -->|1. Carga historial| DB[("SQLite (chatbot-uasd.db)")]
    ORCH -->|2. Búsqueda semántica| RAG["EstatutoRagService (BM25 + NLP)"]
    RAG -->|Consulta índice| KB["EstatutoKnowledgeBase (212 entradas)"]
    KB -->|Extraído de| PDF["ESTATUTO-ORGANICO-UASD.pdf (113 págs.)"]
    ORCH -->|3. Si es relevante: Prompt + Contexto| AI["Proveedor IA (Gemini / OpenAI / Groq)"]
    AI -->|Si no hay API Key o falla| LOCAL["LocalRagFallbackProvider"]
    ORCH -->|4. Guarda respuesta y citas| DB
    ORCH -->|5. Respuesta + Artículos citados| UI
```

### Organización de Carpetas

- `src/ChatbotEstatutoUasd.Web/Models/`: DTOs y modelos de dominio (`EstatutoModels.cs`, `ChatModels.cs`, `AiOptions.cs`).
- `src/ChatbotEstatutoUasd.Web/Services/Pdf/`: Lector PDF (`PdfEstatutoExtractor.cs`) y segmentador normativo (`EstatutoParser.cs`).
- `src/ChatbotEstatutoUasd.Web/Services/Rag/`: Procesador NLP en español (`SpanishTextProcessor.cs`), base de conocimiento (`EstatutoKnowledgeBase.cs`), buscador BM25 (`EstatutoRagService.cs`) y catálogo de las 35 preguntas (`SuggestedQuestionsCatalog.cs`).
- `src/ChatbotEstatutoUasd.Web/Services/Ai/`: Interfaz `IAiChatProvider`, clientes REST (`GeminiChatProvider.cs`, `OpenAiCompatibleChatProvider.cs`), respaldo extractivo (`LocalRagFallbackProvider.cs`) y orquestador (`ChatbotOrchestratorService.cs`).
- `src/ChatbotEstatutoUasd.Web/Data/`: PDF oficial, índice JSON generado (`estatuto-conocimiento.json`) y repositorio SQLite (`ChatHistoryRepository.cs`).
- `src/ChatbotEstatutoUasd.Web/Endpoints/`: Definición de endpoints REST (`ChatbotEndpoints.cs`).
- `src/ChatbotEstatutoUasd.Web/wwwroot/`: Interfaz web responsiva, estilos y componentes JS reutilizables.
- `tests/ChatbotEstatutoUasd.Tests/`: Pruebas automatizadas xUnit.

---

## 4. Forma en que se Integró la Inteligencia Artificial

El proyecto aplica el patrón **RAG (Retrieval-Augmented Generation)** para evitar que el modelo de lenguaje responda desde conocimiento genérico o invente normativas inexistentes:

1. **Procesamiento de Lenguaje Natural (NLP) en Español:**
   - Se eliminan diacríticos únicamente para fines de comparación léxica, preservando la ortografía oficial para la lectura.
   - Se filtran palabras vacías (*stopwords*) y se aplica un *stemmer* ligero para unificar variaciones morfológicas (ej. *elecciones / electoral*, *facultades / facultad*, *postgrado / posgrado*).
   - Se expande la consulta mediante un diccionario de sinónimos del ámbito universitario dominicano (por ejemplo: *profesor/maestro ↔ docente*, *alumno/bachiller ↔ estudiante*, *sanción/falta/ética ↔ disciplinario*, *beca/comedor/salud ↔ bienestar*).
2. **Búsqueda Inteligente (BM25 + Heurísticas Jurídicas):**
   - Cada artículo del Estatuto se puntúa con **BM25 (`k1 = 1.5`, `b = 0.75`)**, otorgando ponderación adicional a coincidencias en el **Título/Capítulo**, coincidencia de **frases clave institucionales** (ej. *Claustro Mayor*, *Consejo Universitario*, *Autonomía Universitaria*) y referencias explícitas a números de artículo (`Art. 32`).
   - Se evalúa el puntaje máximo frente a un **umbral mínimo de relevancia (`3.2`)** para detectar consultas fuera de alcance.
3. **Generación Controlada (*Grounding*):**
   - Los artículos mejor posicionados (por defecto hasta 6) se insertan en un prompt de sistema estricto (`EstatutoPromptBuilder.SystemInstruction`) que ordena al modelo de IA responder **únicamente** con base en los fragmentos suministrados y citar siempre los artículos y capítulos correspondientes.
   - Si no hay clave API configurada o ocurre un error de red/cuota con la API externa, el sistema activa de manera transparente el **Motor RAG Local (`LocalRagFallbackProvider`)**, el cual sintetiza una respuesta estructurada directamente desde los artículos recuperados.

---

## 5. Funcionamiento del Chatbot

El ciclo completo de una consulta sigue cinco pasos:

1. **Entrada del Usuario:** El usuario escribe una pregunta libre o hace clic en una de las **35 preguntas sugeridas** visibles en la interfaz.
2. **Validación y Detección de Intención:** El orquestador valida que la entrada no esté vacía y detecta si se trata de un saludo o solicitud de ayuda general.
3. **Contexto Conversacional Multi-Turno:** Si el usuario continúa una conversación existente (`conversacionId`), se recuperan los turnos previos desde SQLite. Si la pregunta es corta o anafórica (ej. *"¿y cuáles son sus atribuciones?"*), el motor combina el tema de la pregunta anterior para mantener coherencia.
4. **Control de Alcance (Anti-Alucinación):** Si ningún artículo supera el umbral de relevancia (por ejemplo, preguntas de cocina, deportes o tecnología ajena), el chatbot indica con claridad que no tiene información suficiente en el Estatuto Orgánico de la UASD y sugiere temas válidos.
5. **Respuesta, Citas Interactivas y Seguimiento:** La respuesta se muestra en el chat acompañada de botones con los artículos citados (al hacer clic se abre un modal con el texto oficial completo y su página del PDF) y 3 preguntas sugeridas relacionadas.

---

## 6. Uso del Estatuto Orgánico como Fuente Oficial de Información

Para garantizar fidelidad absoluta al documento publicado por la UASD:

- El archivo oficial `ESTATUTO-ORGANICO-UASD.pdf` (113 páginas) es procesado por `PdfEstatutoExtractor` y `EstatutoParser`, omitiendo páginas meramente de índice tabular y normalizando saltos de línea y cortes silábicos con guion.
- Se estructuran **148 artículos** (Artículos 1 al 146 distribuidos en los **Capítulos I al XXII**) junto con **64 definiciones del Glosario Oficial** (Resolución No. 2012-083), totalizando **212 entradas normativas** almacenadas en `Data/estatuto-conocimiento.json` con su número de página de inicio y fin.
- Cada cita mostrada en la interfaz web vincula al artículo exacto y enlaza al PDF oficial para verificación directa.

---

## 7. Pruebas y Verificación

La suite `ChatbotEstatutoUasd.Tests` verifica automáticamente:
- Extracción íntegra de las 113 páginas del PDF oficial y correcta preservación de acentos en español.
- Presencia de las **35 preguntas preelaboradas** del requerimiento y comprobación de que **todas** superan el umbral de relevancia del motor RAG.
- Recuperación precisa de artículos clave (Art. 1, Art. 7, Art. 32, Art. 38, Art. 104, Art. 145).
- Rechazo correcto de preguntas fuera de alcance sin alucinaciones.
- Persistencia completa (creación, consulta y eliminación) de conversaciones y citas en SQLite.
