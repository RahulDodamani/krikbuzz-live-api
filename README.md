# Krikbuzz Live — Real-Time Cricket Scorecard & Fan Engagement Platform

A full-stack, mobile-first real-time cricket scorecard, over-prediction game, moderated fan chat, and grounded AI match assistant built with **ASP.NET Core 8**, **SQL Server**, **Raw WebSockets**, **Google Gemini 2.5 Flash**, and **Angular 19+ PWA**.

---

## Live Deployments

* **Frontend (Angular PWA on Vercel):** https://vercel.app
* **Backend (.NET 8 Web API on Render):** https://onrender.com
* **Health Check Endpoint:** https://onrender.com
* **Database:** Microsoft SQL Server (Somee Cloud)

*(Note: The Render free-tier container sleeps after 15 minutes of inactivity; the first request after idle takes ~30–40 seconds to wake up.)*

---

## Key Features & Bonus Capabilities

### Core Features
* **Real-Time Ball-by-Ball Streaming (`/ws`):** Raw WebSocket endpoint (`wss://<host>/ws?matchId=<id>&since=<seq>`) that replays missed deliveries from SQL Server on reconnect before streaming live events.
* **Always-Live `demo` Match Simulator:** Background service (`DemoMatchSimulator`) automatically bowls deliveries every 3 seconds, calculates overs and run rates, and resets innings seamlessly.
* **Non-Blocking AI Ball Commentary:** Live ball scores broadcast immediately (`<50ms`), while a decoupled background worker (`Channel<int>`) generates 1-line commentary via Gemini 2.5 Flash and pushes a follow-up update.
* **Over Predictions & Live Leaderboard:** Fans lock in run buckets (`"0-5"`, `"6-10"`, `"11+"`) before an over begins (`+10 pts` exact, `+3 pts` adjacent), automatically settled when the 6th legal ball completes.
* **Moderated Live Fan Chat:** Enforces a sliding-window rate limit (**5 messages / 10 seconds** → `HTTP 429`) and structured JSON toxicity moderation (`HTTP 422`).
* **Grounded "Ask the Match" Q&A:** Answers natural-language match questions strictly from deterministic SQL/LINQ match aggregations to prevent hallucinations.

### Bonus Features Implemented
1. **Wicket Push Notifications:** Browser Notification API integration (`🔔 Alerts On` toggle) that triggers real-time system alerts whenever a wicket falls.
2. **Offline-Ready PWA Scorecard:** Configured with `@angular/pwa` Service Worker and `localStorage` state persistence so fans can view cached scorecards and recent balls offline.
3. **Voice "Ask the Match" (🎤):** Hands-free voice Q&A powered by the browser Web Speech API (`SpeechRecognition`).

---

## Tech Stack

| Layer | Technology |
| :--- | :--- |
| **Frontend** | Angular (Signals, Standalone Components), Tailwind CSS, `@angular/pwa` |
| **Backend** | ASP.NET Core 8 Web API, Raw WebSockets (`System.Net.WebSockets`), JWT Bearer Auth |
| **Database** | Entity Framework Core 8, Microsoft SQL Server |
| **AI / LLM** | Google Gemini 2.5 Flash (`gemini-2.5-flash`) with deterministic fallback |
| **Hosting** | Vercel (Frontend), Render Docker Container (Backend), Somee (SQL Server) |

---

## API Contract Reference

| Method | Endpoint | Auth | Description |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/health` | Public | Health check (`{"status":"ok"}`) |
| `POST` | `/api/auth/signup` | Public | Register a new `fan` or `admin` user |
| `POST` | `/api/auth/login` | Public | Authenticate and receive a JWT token |
| `GET` | `/api/matches` | Public | List active matches |
| `GET` | `/api/matches/{id}` | Public | Get match summary and recent deliveries |
| `GET` | `/api/matches/{id}/balls?since={seq}` | Public | Fetch missed deliveries after sequence `seq` |
| `POST` | `/api/matches/{id}/balls` | Admin | Ingest a new delivery manually |
| `WS` | `/ws?matchId={id}&since={seq}` | Public | Live WebSocket stream with gapless replay |
| `POST` | `/api/matches/{id}/predictions` | Fan/Admin | Submit over run-bucket prediction |
| `GET` | `/api/matches/{id}/leaderboard` | Public | Live ranked fan prediction leaderboard |
| `GET` | `/api/matches/{id}/chat` | Public | Fetch recent chat messages |
| `POST` | `/api/matches/{id}/chat` | Fan/Admin | Send moderated, rate-limited chat message |
| `POST` | `/api/matches/{id}/ask` | Public | Ask a grounded question about the live match |

---

## Local Development Setup

### Prerequisites
* .NET 8 SDK
* SQL Server (LocalDB, SQL Express, or cloud SQL Server)
* Node.js 20+ and Angular CLI

### 1. Run the Backend API
```bash
cd KrikbuzzLive
```
Update `ConnectionStrings:DefaultConnection` and `Gemini:ApiKey` in `appsettings.json`, then run:
```bash
dotnet run
```
The API starts locally, auto-creates the database schema and seeded admin (`admin@krikbuzz.live` / `Admin@123`), and starts the `demo` match simulator.

### 2. Run the Angular Frontend
```bash
cd krikbuzz-live-angular
npm install
ng serve
```
Open `http://localhost:4200` in your browser. *(Update `src/app/config.ts` to point to `localhost` if testing against your local API.)*

---

## Documentation
* See [`ARCHITECTURE.md`](./ARCHITECTURE.md) for system diagrams, WebSocket replay guarantees, AI grounding pipeline, and horizontal scaling strategy for 100,000 concurrent fans.
