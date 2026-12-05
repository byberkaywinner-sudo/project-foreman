# ADR 002: Roslyn compilation and CWE-based SAST before anything reaches the output directory

**Status:** Accepted

## Context

A small local model (Llama 3.2 3B and Qwen 2.5 7B were used during development) often produces code that looks plausible but does not compile. It can call APIs that do not exist, or write a SQL schema that disagrees with its own C# entities. An LLM reviewer does not reliably catch these problems. A compiler does. The model also repeats a small set of security mistakes: plain-text or weakly hashed passwords, hard-coded secrets, string-built SQL, and trusting a caller-supplied user ID.

## Decision

Two deterministic checks run on every attempt, before the Security and Reviewer agents.

**1. Rule-based SAST (`StaticVulnerabilityScanner.Scan`)** produces a `ScanResult` of `SastFinding`s, each with a CWE ID and an estimated CVSS score. It covers:

- CWE-89 (SQL injection)
- CWE-798 (hard-coded credentials)
- CWE-327 (weak cryptography)
- CWE-256 / CWE-916 (plain-text or weakly hashed passwords, on both the C# and SQL sides)
- CWE-284 / 285 / 639 / 863 (authorization and IDOR patterns)

Password checks run per scope, statement by statement, and follow aliases only within one method. An unverifiable custom hasher is not assumed to be safe.

**2. `BuildValidator` (Roslyn plus a schema check)** runs next:

- It writes the parsed C# and SQL into a throwaway project directory (`foreman-build-<guid>` under the system temp path, never the output directory). It uses the same file names `FileGenerator` will use, so the code it validates is the code that would be published.
- It compiles with `CSharpCompilation` against BCL references only. It uses C# 12, nullable enabled, and the same implicit usings as `dotnet new classlib`. The output is emitted to a `MemoryStream`, so semantic and binding errors are caught, not just syntax errors.
- `SchemaConsistencyChecker` then checks C# entities against the SQL `CREATE TABLE` definitions. A missing table or column, an incompatible type or an unparseable schema is an error (BV101–BV105). A column with no C# counterpart is only a warning (BV201).

Compile or consistency errors end the attempt with `FAIL` before any LLM review runs. The errors, with line references, go back to the Developer agent as fix input. Only after the final `PASS` does `FileGenerator.PublishApprovedCode` write `Generated_Library.cs` and `Generated_Database.sql`. It writes both through temp files and rolls back, so either both files are updated or neither is.

## Consequences

- Approved output is guaranteed to compile against the .NET 8 BCL. The guarantee is narrow: it says nothing about whether the logic is correct.
- The SAST is heuristic. It does not track data flow across methods, fields or dynamic code, so it can produce false positives. A password passed to another method can trigger CWE-256. The pipeline accepts these and sends targeted fix hints instead of loosening the rules.
- Restricting the code to the BCL (no `PackageReference`) keeps compilation offline and reproducible, but it limits what the generated code can do.
- Running the compiler before the LLM agents saves model calls on code that would be rejected anyway.
