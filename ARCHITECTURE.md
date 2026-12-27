# System Architecture — Krikbuzz Live

## 1. High-Level System Overview

Krikbuzz Live is a real-time, mobile-first cricket scorecard and fan engagement platform designed around low-latency event streaming, deterministic data grounding, and offline resilience.

```text
+-----------------------------------------------------------------------+

|                    Angular 19+ PWA (Vercel HTTPS)                     |
|  - Signals State Store (MatchStreamService)                           |
|  - Native WebSocket Client with auto-reconnect (?since=<seq>)         |
|  - Service Worker (@angular/pwa) + LocalStorage Offline Cache         |
|  - Browser Notification API (Wickets) & Web Speech API (Voice Q&A)    |
+-----------------------------------+-----------------------------------+
                                    |
                    HTTPS REST API  |  WSS Raw WebSocket (/ws)
                                    v
+-----------------------------------------------------------------------+

|                 ASP.NET Core 8 Web API (Render Docker)                |
|                                                                       |
|  +-----------------------+     +-----------------------------------+  |
|  |   REST Controllers    |     |     MatchWebSocketHub (Singleton) |  |
|  | - AuthController      |     | - ConcurrentDictionary Room Map   |  |
|  | - MatchesController   |     | - DB Replay (Seq > since)         |  |
|  | - PredictionsCtrl     |     | - Multi-client JSON Broadcast     |  |
|  | - EngagementCtrl      |     +-----------------------------------+  |
|  +-----------+-----------+                       ^                    |
|              |                                   |                    |
|              v                                   |                    |
|  +-----------------------+     +-----------------+-----------------+  |
|  |     MatchService      |---->|    CommentaryBackgroundWorker     |  |
|  | - Atomic Ball Ingest  |     | - Unbounded Channel<int> Queue    |  |
|  | - Over-End Scoring    |     | - Non-blocking Gemini 2.5 Flash   |  |
|  +-----------+-----------+     +-----------------+-----------------+  |
+--------------|-----------------------------------|--------------------+

               | EF Core 8                         | HTTPS
               v                                   v
+------------------------------+     +----------------------------------+

|    SQL Server (Somee Cloud)  |     |      Google Gemini 2.5 Flash     |
|  - Users, Matches, Balls     |     |  - 1-line Ball Commentary        |
|  - Predictions (Unique Idx)  |     |  - Structured JSON Chat Filter   |
|  - ChatMessages              |     |  - Grounded Match Q&A            |
+------------------------------+     +----------------------------------+
```

---

## 2. Core Architectural Decisions

### A. Real-Time Delivery & Gapless Reconnect Replay (`/ws`)
* **Protocol Choice:** Raw WebSockets (`app.UseWebSockets()`) are used instead of a proprietary wrapper to guarantee strict contract compliance at `/ws?matchId=<id>&since=<seq>` and lightweight JSON framing.
* **Monotonic Sequence Numbers:** Every delivery in a match increments `Match.LastSeq` and is persisted with a unique composite index on `(MatchId, Seq)`.
* **Replay Ordering Guarantee:** When a client connects or reconnects after a mobile network drop with `since=42`:
  1. `MatchWebSocketHub` queries SQL Server for `Balls WHERE MatchId = @id AND Seq > 42 ORDER BY Seq ASC`.
  2. Missed deliveries are streamed sequentially over the socket **before** the client's `WebSocket` instance is registered in the active broadcast room (`ConcurrentDictionary<Guid, WebSocket>`), preventing out-of-order frames.

### B. Non-Blocking AI Commentary Pipeline
* **Zero Latency Impact on Live Score:** Calling an external LLM inline during ball ingestion would add 500ms–1,500ms of latency to live score updates.
* **Decoupled Producer-Consumer Pattern:**
  1. `MatchService.RecordBallAsync` saves the ball to SQL Server and immediately broadcasts `"type": "ball"` to all connected clients (<50ms).
  2. It writes `ball.Id` into `CommentaryQueue` (backed by `System.Threading.Channels.Channel<int>`).
  3. `CommentaryBackgroundWorker` (`BackgroundService`) consumes ball IDs asynchronously on a background task, calls `GeminiAiService` (with deterministic fallback templates if offline/unconfigured), updates `Ball.Commentary` in SQL Server, and broadcasts a second `"type": "commentary"` event keyed by `seq`.

### C. Grounded "Ask the Match" (Anti-Hallucination Design)
* **Deterministic Aggregations First:** LLMs are prone to arithmetic errors when given raw ball-by-ball logs. Before invoking Gemini, `EngagementController.AskMatch` computes exact metrics directly in C#/SQL:
  * Current score, wickets, formatted overs (`LegalBalls / 6 . LegalBalls % 6`), and current run rate.
  * Top 3 batters (runs and legal balls faced) and top 3 bowlers (wickets and runs conceded).
  * Formatted summary of the last 6 deliveries.
* **Strict Prompt Grounding:** Only this verified JSON payload is injected into the prompt with explicit instructions to answer strictly from the provided fields and refuse to estimate or invent missing data.

### D. Over Predictions & Concurrency Integrity
* **Database-Level Idempotency:** A unique composite index on `(MatchId, UserId, Innings, Over)` prevents race conditions or duplicate submissions from the same fan for the same over.
* **Over-Lock Enforcement:** Submissions are rejected (`HTTP 400`) if `RequestedOver <= CurrentOver` (where `CurrentOver = (LegalBalls / 6) + 1`).
* **Automated Settlement:** When the 6th legal ball of an over is recorded (`IsLegal && LegalBalls % 6 == 0`), `MatchService` sums the runs in that over, maps them to `"0-5"`, `"6-10"`, or `"11+"`, awards `+10` points for exact matches and `+3` points for adjacent buckets, and pushes a `"leaderboard"` broadcast.

### E. Chat Moderation & Rate Limiting
* **Sliding-Window Rate Limiter:** `EngagementController` tracks per-user timestamps in a thread-safe `ConcurrentDictionary<Guid, Queue<DateTime>>`, rejecting bursts exceeding **5 messages per 10 seconds** with `HTTP 429 Too Many Requests`.
* **Two-Stage Content Filtering:** Messages pass through a fast local keyword blocklist followed by a structured JSON toxicity classification prompt (`{"abusive": true/false}`) via Gemini, rejecting abusive messages with `HTTP 422 Unprocessable Entity` prior to persistence or broadcast.

### F. Frontend Architecture (Angular Signals + PWA)
* **Reactive State Management:** `MatchStreamService` encapsulates the WebSocket lifecycle and exposes fine-grained Angular `signal()` primitives (`match`, `balls`, `chat`, `leaderboard`, `wsConnected`, `isOffline`).
* **Offline-First PWA:** Configured with `@angular/pwa` (`ngsw-config.json`) to cache the application shell and static assets, paired with an Angular `effect()` that persists the latest scorecard and recent deliveries to `localStorage` so fans can view the last known scorecard while completely offline.

---

## 3. Scaling Bottlenecks & Path to 100,000 Concurrent Fans

If traffic scales from a single demo instance to **100,000 concurrent fans**, three primary bottlenecks emerge and are resolved as follows:

| Layer | Current Single-Node Bottleneck | Production Solution at 100k Fans |
| :--- | :--- | :--- |
| **WebSocket Fan-Out** | `MatchWebSocketHub` stores sockets in local process memory (`ConcurrentDictionary`). Horizontal scaling breaks cross-node broadcasts, and a single node hits OS socket/memory limits. | Run multiple stateless API nodes behind an L7 load balancer (ALB/NGINX) and connect them via **Redis Pub/Sub** so a ball ingested on Node A broadcasts to sockets held on Nodes A–Z. |
| **Rate Limiting** | In-memory `ConcurrentDictionary` per process allows users to bypass the 5-msg/10s limit across load-balanced nodes. | Move rate-limiting counters to **Redis** (`INCR` + `EXPIRE` or Lua sliding-window script) for cluster-wide enforcement. |
| **Database Contention** | High-frequency reads (`GET /matches`, reconnect replays) and chat/prediction writes hit a single SQL Server instance. | Cache hot match snapshots and replay buffers (`last 50 balls`) in **Redis**, route read queries to **SQL Read Replicas**, and batch chat/prediction writes via a message broker (RabbitMQ/Kafka). |
