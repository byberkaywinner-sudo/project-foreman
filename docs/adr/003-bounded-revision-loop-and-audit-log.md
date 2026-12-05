# ADR 003: Bounded revision loop and append-only audit log

**Status:** Accepted

## Context

Feeding errors back to the model can fix real problems: a missing code block, a compile error, a blocking SAST finding. An unbounded repair loop has three risks, though. It can wander, with each fix introducing a new problem. It can overflow the local model's context window. It can make run time unpredictable. Separately, a security tool that rejects code has to explain why, and that explanation must not leak the secrets it found.

## Decision

**Bounded attempts.** `QualityPipeline` runs at most `maxAttempts = 2` full attempts: the first generation plus one revision. After a `FAIL` on the first attempt, the Developer agent receives:

- the blocking SAST findings
- the build diagnostics with the offending lines
- the normalized Security report
- its own previous code (`BuildRetryContext`)
- targeted hints for known failure patterns, such as IDOR, Base64 used as "encryption", or a password moved across methods

If the second attempt is not `PASS`, the run is rejected.

Agent calls have a separate, smaller retry. `RunAgentWithRetryAsync` retries a step once when the model returns a transport or error response. This does not use up a revision attempt.

Self-healing is narrow. A partial scan skips straight to the next attempt only when its sole cause is a missing ```csharp or ```sql block and attempts remain. Every other partial or failed scan ends the run with `ERROR`.

**Append-only audit log.** `FileGenerator.SaveAuditReport` appends one section per task (`## Görev #N`) to `Security_Audit_Report.md` with `File.AppendAllText`. Earlier entries are never rewritten. Each section records every attempt's gate status and reasons, SAST findings, build results and the publish outcome, including rejected runs. `AuditRedactor` masks password, secret, API key and token values before anything is written.

## Consequences

- Run time and context use are bounded. The worst case is 2 attempts × (Developer + Security + Reviewer) calls, plus at most one transport retry per agent call.
- Some fixable tasks are rejected because two attempts are not enough. This trade is deliberate: a rejected run with a clear audit trail is better than code accepted after many uncontrolled rewrites.
- Rejected code is not saved as a `.rejected` copy. The audit report explains the rejection without leaving unapproved code on disk.
- The audit file grows without limit and has no tamper protection. "Append-only" is a property of how the application writes, not of the file system.
