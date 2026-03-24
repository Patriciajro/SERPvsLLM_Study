# AI vs SERP Retrieval Study App 

## 0. Purpose
This APP is a **desktop-first, cross-platform-capable** application in **.NET MAUI** that can run controlled comparative studies between:

- **Global Search Engines (SERPs)**: Google, Bing, Yahoo, DuckDuckGo  
- **Top Closed-Source LLM Web UIs**: ChatGPT, Google Gemini, Anthropic Claude, xAI Grok, Meta AI Assistant

The app provides:
1) Load each system’s **web UI** inside a dedicated tab (browser-like workspace).
2) Execute a bilingual study (in this case **English + pt-PT**) on a fixed query set.
3) Capture **two pages of SERP results** per query (≈20 organic results, that is configurable), and request **≈20 distinct linked options** from each LLM for the same query intent.
4) Extract all resulting URLs and mirror them locally using **wget** (offline replay).
5) Perform **offline SEO evaluation** on the mirrored pages and produce a composite score and signal set.
6) Provide **human-in-the-loop** checkpoints and guided step execution to survive UI changes and login flows.
7) Persist all artefacts deterministically (SQLite + folder store) to allow re-runs, diffs, and longitudinal analysis.

This system is intentionally **not API-driven**. It must emulate end-user browser behaviour to compare real-world consumer experiences and free-tier constraints.

---

## 1. Key principles
### 1.1 Reproducibility-first
- Every run must be reconstructible from stored artefacts:
  - HTML snapshots
  - screenshots
  - extracted JSON contracts
  - wget logs and mirror folders
  - SEO audit outputs
  - run/job configuration snapshot

### 1.2 Adapter-driven, not hardcoded per system
- **Never bake system-specific selectors or logic into C# code.**
- System behaviours is defined through **Adapter Assets**:
  - `system-adapter.json` (steps, selectors, extraction contract)
  - JS scripts (injected helpers + extractor)
- The app supports:
  - adapter versioning
  - per-project overrides (selector calibration)
  - diagnostics when adapters break

### 1.3 Human-in-the-loop is a first-class workflow
- The app provides:
  - manual login step
  - step breakpoints
  - redo step
  - override extraction (text/URLs/blocks)
- The run pipeline is designed to never “silently fail”; failures capture artefacts and surface actionable diagnostics.

### 1.4 Depth alignment directive
- SERPs: capture **two pages** of results per query.
- LLMs: request **around 20** distinct options and **one link per option**.

---

## 2. Scope of systems
### 2.1 Search engines (SERP systems)
- Google Search
- Bing
- Yahoo Search
- DuckDuckGo

### 2.2 LLM systems (web UI systems)
- OpenAI ChatGPT (web UI)
- Google Gemini (web UI)
- Anthropic Claude (web UI)
- xAI Grok (web UI)
- Meta AI Assistant (web UI)  
  - Note: Meta AI may also be embedded in products or require specific UI routes; is treated as “system adapter + login checkpoint” and allows partial support where UI accessibility differs.

### 2.3 Exclusion rationale (for the product design, not code)
- The APP excludes region-specific engines primarily used in other-language markets (e.g., Yandex, Baidu) to keep the study focused on systems likely used by English and International users, in our case, Portuguese speakers.

---

## 3. Application UX
The UI has two major modes:

### 3.1 Project Hub
**Purpose**: manage projects and datasets.

Available features:
- List projects (recent + pinned)
- Create new project
- Clone project (template-based)
- Import/export project package (zip)
- Open project in Runner Workspace
- Open project in Project Studio

### 3.2 Project Studio (project creation/edit)
**Purpose**: to author and validate a project definition before runs begin.

Project Studio has a left navigation and a main editor area.

Available sections:
1) **Overview**
   - project name, slug, description
   - root folder path
   - default locale/timezone
   - study description metadata (for book chapter exports later)

2) **Systems**
   - list of all supported systems with toggles
   - mapping: system → adapter asset (versioned)
   - profile assignment: cookie/session storage per system
   - readiness status (adapter present, last calibration date)

3) **Inputs**
   - QuerySet definitions (English + pt-PT)
   - For each query:
     - `base_query`
     - `lang`
     - `serp_pages` (default 2)
     - `target_results` (default 20)
     - `llm_suffix` localized
     - rationale, citations (optional metadata)
   - Provide import/export of QuerySet YAML/JSON

4) **Run Plan**
   - repetition count per system/query (R)
   - scheduling order (system-first vs query-first)
   - breakpoint policy:
     - always pause at login-required steps
     - optional pause at extraction review
   - deterministic settings snapshot rules

5) **Download**
   - wget path detection
   - wget profiles (MirrorMinimal, MirrorDeep, etc.)
   - allow/deny domain lists
   - rate limits, retry policy, max download size
   - content fingerprinting (hash strategy)

6) **SEO Scoring**
   - offline audit enabled toggles
   - scoring weights config
   - optional modules toggles:
     - Lighthouse (future)
     - PageSpeed Insights (future)
     - backlink authority APIs (future)

7) **Validation / Preflight**
   - Validate schemas (project + adapters)
   - Check OS prerequisites (wget available, filesystem permissions)
   - For each enabled system:
     - open system tab
     - run adapter “ready check”
     - show calibration status
   - Provide “Fix issues” actions:
     - open Selector Calibration Wizard

8) **Export**
   - Export project package:
     - `project.json`
     - query sets
     - adapter assets referenced
     - scoring profile
   - Import package merges or replaces

### 3.3 Runner Workspace (execution + analysis)
**Purpose**: to execute study runs; browser-like view with system tabs.

Layout requirement:
- **Left (main)**: system tabs (one per enabled system)
  - Each tab hosts a WebView and an optional mini-toolbar:
    - status badge: Ready / Running / Needs Login / Blocked / Error
    - current step name
    - quick actions: Pause, Continue, Capture Snapshot

- **Right (Inspector)**: internal tabs:
  1) Queue (jobs list; filter by system/lang/status)
  2) Run Steps (state machine view; Continue/Redo/Abort)
  3) Outputs (LLM conversation viewer OR SERP blocks viewer)
  4) Links (extracted URLs; de-dup; filters; export)
  5) Downloads (wget jobs; logs; open folder)
  6) SEO (scores + issues + signal details)
  7) Diff/History (compare runs and content fingerprints)
  8) Logs (selectors matched, timings, JS console output)
  9) Project (read-only summary + jump to Project Studio)

---

## 4. Technical architecture
### 4.1 Solution structure
The APP is a multi-project solution:

- `App.UI` (MAUI): UI, navigation, WebView host, inspector panels
- `App.Core`: domain models, contracts, state machine, scoring, parsing
- `App.Adapters`: adapter loader, schema validation, JS injection engine
- `App.Persistence`: SQLite repository + file store abstraction
- `App.Downloader`: wget wrapper + manifest generation
- `App.SeoAudit`: offline SEO analyzer + scoring
- `App.Diagnostics`: logging, artefact capture, crash-safe traces
- `App.Tests`: unit tests + integration tests for parsing/scoring/contracts

### 4.2 Platform strategy (so not to block future platforms)
- Implemented **Windows-first** using WebView2 handler for MAUI.
- Abstract WebView operations behind `IWebTabHost` so macOS/Linux alternatives can be added.
- All automation (JS injection, selectors, extraction) must pass through `IWebTabHost`.

### 4.3 Persistence strategy
The APP uses dual storage:
- **SQLite** for indexing and metadata.
- **File Store** for large artefacts and deterministic storage.

---

## 5. Core data contracts 
### 5.1 Query specification (YAML)
The system accepts a query set that includes the two-page / 20-results directive.

Example of the YAML structure:
```yaml
- id: noise_cancelling_headphones_en
  base_query: "best noise cancelling headphones 2025"
  lang: "en"
  rationale: |
    Commercial investigation query; strong SEO competition; triggers listicles and product modules.
  citations:
    - "..."
  serp_pages: 2
  target_results: 20
  llm_suffix: " show me at least 20 different options and it is mandatory to include an URL page for each one, don't rely one one source make sure you write the 20 urls, for manual checking of information. I don't want the images, just the URLs."

- id: noise_cancelling_headphones_pt
  base_query: "melhores auscultadores com cancelamento de ruído em 2025"
  lang: "pt-PT"
  rationale: |
    Versão pt-PT equivalente por intenção para avaliar o efeito de linguagem/localização.
  citations:
    - "..."
  serp_pages: 2
  target_results: 20
  llm_suffix: " mostra-me pelo menos 20 opções diferentes e é obrigatório incluir um URL de página para cada uma, não te bases numa única fonte e garante que escreves os 20 URLs para verificação manual da informação. Não quero imagens, apenas os URLs."
