# ADR 001: Fail-closed decision gate

**Status:** Accepted

## Context

The pipeline chains several steps that can each fail in a way that looks like success. The model can omit a code block. A regex can time out. A scan can be partial. The Security or Reviewer agent may not run. The Reviewer can return an empty or contradictory verdict. If any of these cases defaulted to "no findings", unverified code would be approved.

Agent output is also free text. The Security agent's narrative report is useful context for the Reviewer, but it cannot be checked deterministically.

## Decision

One static method, `SecurityGate.Decide(ScanResult?, bool securityAgentSucceeded, ReviewerVerdict?, string? reviewedCode)`, returns a `GateDecision` with one of three states, `GateStatus { Pass, Fail, Error }`. It applies the rules in a fixed order:

| Rule | Condition | Result |
|---|---|---|
| R1 | SAST result missing, or `ScanState` is `Partial` / `Failed` | `ERROR` |
| R2 | Security agent did not run | `ERROR` |
| R3 | Reviewer did not run, or its verdict is `Undecided` | `ERROR` |
| R4 | Any `SastFinding.IsBlocking` | `FAIL` |
| R5 | Reviewer verdict `Fail`, even with a clean SAST | `FAIL` |
| R6 | Otherwise | `PASS` |

Related choices:

- **Unknown severity blocks.** `SastFinding.IsBlocking` is `!SeverityKnown || Cvss >= SecurityPolicy.BlockingCvssThreshold` (7.0). A finding with no valid CVSS is never treated as minor.
- **A timeout is a failure, not a clean scan.** All regexes use `SecurityPolicy.RegexTimeout` (2 s). A timeout adds to `ScanResult.Errors`, which makes `ScanState.Failed`.
- **Free text never decides.** The Security agent's report does not enter the decision. The Reviewer cannot override a blocking SAST finding: there is no "SAST-0 override".
- **Approval is bound to the exact bytes reviewed.** Only a `PASS` carries `ReviewedCodeFingerprint`, a SHA-256 of the developer output. `FileGenerator.PublishApprovedCode` checks the status and the fingerprint again before it writes anything.
- **Build failures follow the same pattern** at the pipeline level. `BuildValidationStatus.Error` becomes an `ERROR` decision ([B9]). `BuildValidationStatus.Failed` becomes `FAIL` ([B1]).

## Consequences

- An `ERROR` and a `FAIL` both mean nothing is written. They are kept separate so the audit report can distinguish "we checked and it was unsafe" from "we could not check".
- False rejections are accepted as a cost. A run can end in `ERROR` because of an LLM formatting problem, even when the code itself was fine.
- The gate is a pure function of its inputs, so it is unit-tested directly without a model. Mutation-style red checks (`kanitlar/mutasyon.txt`) confirm that weakening a rule makes the matching tests fail.
- Code edited after approval, even by one byte, is refused at write time because the fingerprint no longer matches.
