# AI Critique runs on a provider-agnostic inference service, self-hosted first with cloud fallback

AI critique is a paid feature and a key cost centre. Rather than calling a cloud AI API directly, the platform routes all inference through an abstracted service interface. The primary backend is a self-hosted vision model (e.g. a fine-tuned LLaVA variant via Ollama on a fly.io GPU machine); when unavailable or insufficient, requests fall back to a cloud provider (Claude API). This keeps per-critique costs controllable at scale, avoids locking member photos into third-party APIs, and lets the model be swapped or upgraded without changing application code.

## Considered Options

- **Cloud API only (Claude / GPT-4o):** Simpler to operate but cost-unpredictable at scale and ties member image data to a third party.
- **Self-hosted only:** Maximum cost control but no resilience if the inference server is down.
- **Self-hosted primary + cloud fallback (chosen):** Balances cost, resilience, and data sovereignty.

## Consequences

- App deployment (Vercel / fly.io) and inference hosting (GPU machine) are separate services — the AI critique service must be independently deployable.
- All AI-generated critique must be clearly labelled as AI-sourced in the UI — this is a product requirement, not just a technical one.
- Model quality on actual beginner wildlife/birding photos must be validated before launch; the abstraction layer makes it possible to swap if quality is insufficient.
