# Chatbot Web Inteligente — Estatuto Orgánico de la UASD

Aplicación web conversacional impulsada por Inteligencia Artificial y arquitectura **RAG (Retrieval-Augmented Generation)** para consultar en lenguaje natural el **Estatuto Orgánico de la Universidad Autónoma de Santo Domingo (UASD)**.

Proyecto Final — **Laboratorio de Lenguaje de Programación III – Web**.

---

## Fuente Oficial de Información

Toda la base de conocimiento del sistema se extrae directamente del documento oficial del Estatuto Orgánico de la UASD:
- **URL oficial:** <https://postgrado.uasd.edu.do/wp-content/uploads/2024/06/ESTATUTO-ORGANICO-UASD.pdf>
- **Cobertura indexada:** 113 páginas, **148 artículos** (Capítulos I al XXII) y **64 términos del Glosario Oficial** (Resolución No. 2012-083 del Consejo Universitario).

---

## Características Principales

- **Interfaz Web Moderna y Responsiva:** Adaptable a computadoras, tabletas y teléfonos móviles, con tema claro y modo oscuro, historial lateral persistente y barra de entrada conversacional.
- **35 Preguntas Sugeridas Preelaboradas:** Organizadas en 5 categorías temáticas (Identidad y Misión, Gobierno y Autoridades, Facultades/Escuelas/Recintos, Docentes y Estudiantes, Investigación/Postgrado/Extensión/Bienestar/Disciplina/Patrimonio) con buscador instantáneo.
- **Búsqueda Inteligente + IA Grounded (RAG):** Procesamiento de lenguaje natural en español (normalización Unicode, stopwords, stemming ligero, expansión semántica universitaria) + puntuación BM25 + generación mediante **Google Gemini API** (con soporte opcional para **OpenAI** o **Groq**) y **Motor RAG Local** automático como respaldo para evitar respuestas inventadas.
- **Citas Verificables:** Cada respuesta muestra botones clicables con los artículos y páginas oficiales utilizados, abriendo un modal con el texto íntegro del artículo y un explorador completo del Estatuto.
- **Control Anti-Alucinación:** Si una pregunta no corresponde al contenido del Estatuto Orgánico, el chatbot lo informa explícitamente sin inventar información.
- **Historial Persistente en SQLite:** Conversaciones multi-turno almacenadas en `Data/chatbot-uasd.db`.

---

## Stack Tecnológico

- **Backend / API REST:** C# (.NET 10 / ASP.NET Core Minimal API)
- **Extracción PDF:** Lector PDF 1.4 implementado en C# puro (`ZLibStream` + mapas `/ToUnicode`)
- **Motor NLP / RAG:** Procesador de texto en español + índice BM25 en memoria
- **Inteligencia Artificial:** Google Gemini REST API (`gemini-3.5-flash`), OpenAI (`gpt-4o-mini`), Groq (`llama-3.3-70b-versatile`) y respaldo extractivo RAG local
- **Base de Datos:** SQLite (`Microsoft.Data.Sqlite`)
- **Frontend:** HTML5 semántico, CSS3 responsivo y JavaScript modular (ES Modules)
- **Pruebas Automatizadas:** xUnit (`ChatbotEstatutoUasd.Tests`)

---

## Cómo Ejecutar el Proyecto Localmente

### Prerrequisitos
- [.NET SDK 10.0](https://dotnet.microsoft.com/download) o superior.

### 1. Configurar el proveedor de Inteligencia Artificial (Opcional / Recomendado)
El chatbot funciona de inmediato sin configuración usando el **Motor RAG Local**, pero para habilitar generación conversacional con **Google Gemini** (capa gratuita disponible en Google AI Studio):

1. Copia `.env.example` a `.env` en la raíz del proyecto.
2. Obtén una API Key gratuita en [Google AI Studio](https://aistudio.google.com/apikey) y colócala en `.env`:
   ```env
   AI_PROVIDER=Gemini
   GEMINI_API_KEY=tu_api_key_aqui
   GEMINI_MODEL=gemini-3.5-flash
   ```
   *(También puedes usar `AI_PROVIDER=OpenAI` con `OPENAI_API_KEY` o `AI_PROVIDER=Groq` con `GROQ_API_KEY`.)*

### 2. Ejecutar la aplicación web
```bash
dotnet run --project src/ChatbotEstatutoUasd.Web
```
Luego abre en tu navegador: **`http://localhost:5085`**

### 3. Ejecutar las pruebas automatizadas
```bash
dotnet test ChatbotEstatutoUasd.slnx
```

---

## Endpoints de la API REST

| Método | Ruta | Descripción |
| :--- | :--- | :--- |
| `GET` | `/api/health` | Estado del servicio, motor IA activo y estadísticas del Estatuto |
| `POST` | `/api/chat` | Envía una pregunta (`{"pregunta": "...", "conversacionId": "..."}`) |
| `GET` | `/api/preguntas-sugeridas` | Retorna las 35 preguntas preelaboradas por categoría y destacadas |
| `GET` | `/api/conversaciones` | Lista el historial de conversaciones guardadas |
| `GET` | `/api/conversaciones/{id}` | Obtiene los mensajes y fuentes de una conversación |
| `DELETE` | `/api/conversaciones/{id}` | Elimina una conversación del historial |
| `GET` | `/api/estatuto/resumen` | Estructura temática de Títulos y Capítulos del Estatuto |
| `GET` | `/api/estatuto/buscar?q=...` | Búsqueda directa en los artículos y glosario del Estatuto |
| `GET` | `/api/estatuto/articulo/{id}` | Texto completo oficial de un artículo o entrada del glosario |

---

## Documentación Técnica

Consulta el documento técnico completo del proyecto en [`docs/DOCUMENTO_TECNICO.md`](docs/DOCUMENTO_TECNICO.md).
