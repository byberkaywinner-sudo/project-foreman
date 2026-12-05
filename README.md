# Project Foreman

**A fail-closed, multi-agent code-generation pipeline for a local LLM, with deterministic security gates (DevSecOps).**

[Türkçe README](README.tr.md) • Graduation project, Information Systems & Technologies, Mersin University • Work in progress

LLM-generated code is usually trusted because the model says it is fine. Project Foreman does not trust the model's verdict: a natural-language task (e.g. *"a digital wallet with user registration, login and money transfer"*) is turned into C# and a SQL schema by a local model (LM Studio), and the output must then pass rule-based SAST, a real Roslyn compilation and a C#↔SQL schema consistency check. **Code that is not approved is never written to disk.**

![Agent workflow](kanitlar/onizleme/sunum_Workflow_done.png)

## Highlights

| | |
|---|---|
| **Fail-closed decision gate** | Every run ends in `PASS`, `FAIL` or `ERROR`. Any blocking SAST finding, compiler error or Reviewer `FAIL` rejects the code; an incomplete scan is an `ERROR`, never a pass. |
| **CWE-based SAST** | Rule-based checks for plain-text and weakly hashed passwords (CWE-256/916), hard-coded secrets (CWE-798), SQL injection (CWE-89), broken crypto (CWE-327) and authorization / IDOR patterns (CWE-284/285/639/863). |
| **Compiler-verified output** | `BuildValidator` compiles the generated code in memory with Roslyn (`CSharpCompilation`) and checks that C# entities and the SQL `CREATE TABLE` schema agree. |
| **Bounded revision loop** | On failure the Developer agent receives compiler errors, SAST findings, its own previous code and targeted fix instructions; at most 2 attempts, then the run is rejected. |
| **Audit trail** | Every task is appended to `Security_Audit_Report.md`; only approved code becomes `Generated_Library.cs` and `Generated_Database.sql`. |
| **Tested** | 285 automated tests: 182 core tests (including regression tests on real model outputs) and 103 application-layer tests. Mutation-style "red checks" confirm that breaking a rule makes the matching tests fail. |

## Architecture

```mermaid
flowchart LR
    T["Task<br/>(natural language)"] --> F[Foreman<br/>analysis]
    F --> P[Planner<br/>data contract + tasks]
    P --> D[Developer<br/>C# + SQL schema]
    D --> S["SAST<br/>CWE rules"]
    S --> B["BuildValidator<br/>Roslyn compile + schema check"]
    B --> SEC[Security agent]
    SEC --> R[Reviewer agent]
    R --> G{"Decision gate<br/>fail-closed"}
    G -- "FAIL (attempt < 2)<br/>errors + findings fed back" --> D
    G -- PASS --> W["Write files<br/>+ audit report"]
    G -- "FAIL / ERROR" --> X[Rejected:<br/>nothing written]
```

| Stage | Responsibility |
|---|---|
| **Foreman** | Analyses the task into entities, operations and security needs |
| **Planner** | Derives the data contract and the implementation tasks |
| **Developer** | Generates C# (.NET BCL only, in-memory `List<T>`) and a SQL `CREATE TABLE` schema |
| **SAST** | Deterministic, rule-based static analysis with CWE identifiers |
| **BuildValidator** | Compiles the code with Roslyn and checks C# ↔ SQL schema consistency |
| **Security / Reviewer** | LLM security report and content-based verdict |
| **Decision gate** | `SecurityGate.Decide`: any blocking finding, build error or Reviewer `FAIL` rejects the code |

### Desktop UI (WinForms)

A dark-themed .NET 8 WinForms app shows the live agent workflow, generated C# and SQL, build validation, the security audit and settings. For approved tasks, **Build & Run UI (.exe)** reads the approved library with Roslyn, generates a WinForms front end for it, builds it with `dotnet build -c Release` and launches `GeneratedApp.exe`.

> The screenshots in `kanitlar/onizleme` were rendered on Linux with Mono + Xvfb using **sample data**; the Windows look differs. The UI text is in Turkish.

## Quick start (Windows)

Prerequisites: **.NET 8 SDK** and **LM Studio** on `http://localhost:1234` with an instruct model loaded (e.g. `qwen2.5-7b-instruct`; context ≥ 12,288, thinking off, Max Concurrent Predictions = 1).

```powershell
dotnet build Foreman_WinForms.sln
dotnet run --project ForemanTests          # expected: Toplam: 182 | Geçen: 182
dotnet run --project ForemanAppTests       # expected: Toplam: 103 | Geçen: 103
dotnet run --project ProjectForeman.WinForms
```

The test suites run without LM Studio (the application tests use a fake LM handler). `Publish_WinForms.bat` produces a single executable and a desktop shortcut; see [`BENIOKU_WINDOWS.md`](BENIOKU_WINDOWS.md) (Turkish) for build, test and manual verification steps.

## Design decisions

Architecture Decision Records in [`docs/adr/`](docs/adr/):

- [ADR 001: Fail-closed decision gate](docs/adr/001-fail-closed-decision-gate.md)
- [ADR 002: Roslyn compilation and CWE-based SAST before anything reaches the output directory](docs/adr/002-in-memory-roslyn-and-cwe-sast-gates.md)
- [ADR 003: Bounded revision loop and append-only audit log](docs/adr/003-bounded-revision-loop-and-audit-log.md)

## Repository layout

```
ProjectForeman/            Core: agents, SAST, BuildValidator, SecurityGate, FileGenerator (single-file Program.cs)
ForemanTests/              Core tests (182) + regression tests on real model outputs
ProjectForeman.App/        Orchestrator, events, presenters, UI generator (AppGen); UI-independent logic
ProjectForeman.WinForms/   Desktop UI (net8.0-windows)
ForemanAppTests/           Application-layer tests (103)
docs/adr/                  Architecture Decision Records
kanitlar/                  Test output, mutation (red-check) results and preview screenshots
TESLIM_RAPORU.md           Change log with rationale, evidence and unverified points (Turkish)
```

## Known limitations

- **Prototype scope:** generated code does not connect to a database; the SQL is a schema only, with at most 4 entities.
- **SAST is heuristic:** it does not track inter-procedural data flow. Functional logic errors (e.g. a wrong balance condition) are left to the LLM Reviewer.
- **Model non-determinism:** results from a single run should not be generalised.
- **Test secret:** `sk-live-1234567890abcdef` in the tests is a fake value used to prove that SAST catches hard-coded secrets.

## License

[MIT](LICENSE) © 2026 İbrahim Berkay Tunçdemir
