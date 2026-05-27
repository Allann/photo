# Azure-hosted ASP.NET Core API with Next.js frontend

The founder is a senior .NET developer. While AI assistance can scaffold any stack, debugging and maintenance require the developer to read and reason about the code — so the backend language must be familiar. This rules out a pure JavaScript/TypeScript monolith in favour of a split: Next.js for the frontend (no mature .NET alternative for modern web UI) and ASP.NET Core for the API (C#, familiar territory).

Azure is chosen over Vercel/fly.io because the .NET tooling integration is excellent, the ecosystem is familiar, and it hosts both the persistent workloads (image processing, AI inference via Azure Container Apps) and the application tier in one place.

## Stack

| Concern | Choice |
|---|---|
| Frontend | Next.js (TypeScript) on Azure Static Web Apps |
| API | ASP.NET Core (C#) on Azure App Service or Container Apps |
| Database | PostgreSQL on Azure |
| Image storage | Azure Blob Storage |
| Image processing + AI inference | Azure Container Apps (persistent, GPU-capable) |
| Auth | ASP.NET Core Identity + Clerk |

## Considered Options

- **Vercel + fly.io + Cloudflare R2 + Neon:** Best-in-class developer experience for a JS-native developer, but puts the entire codebase in an unfamiliar language for a solo .NET developer who will maintain it alone.
- **Full Azure with Blazor WASM:** Keeps everything in C# but Blazor WASM's component ecosystem is too thin for a community platform of this kind.
- **Chosen — Azure + ASP.NET Core API + Next.js frontend:** Familiar backend, modern frontend, single cloud provider for operational simplicity.

## Consequences

- Frontend (TypeScript) and backend (C#) are different languages — AI assistance bridges this but the developer should maintain enough TypeScript literacy to review frontend code.
- Azure Container Apps hosts both the image processing pipeline and AI inference service, keeping persistent workloads off serverless tiers.
- All image serving, watermarking, and C2PA embedding runs in Container Apps — not in the API or frontend.
