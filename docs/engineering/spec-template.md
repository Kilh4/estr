# SPEC <task-id> — <one-line goal>

> Template for every `.work/<task-id>/SPEC.md` (model-routing.md §4, engineering-rules.md). Written by Claude Opus. Delete the hints in
> angle brackets; keep every heading, and write «لا ينطبق» with the reason where a section does not apply.

Category: <A1 | A2 | B | C>. Executor: <agent/model/effort>. Base commit: <sha>. BR ids: <BR-…>.

## 1. Goal and what exists
- Goal: <the result, in the user's words>.
- Found in the code (searched before writing): <files and functions that already do part of it>.
- Reused / changed / added: <three short lists>.

## 2. Business rules (testable form)
| BR | Who (role, place, tenant) | Does what | On which record | In which state | Until when | Source |
| --- | --- | --- | --- | --- | --- | --- |

## 3. Path (only when the change crosses modules or layers)
```mermaid
flowchart RL
  entry["entry point: Angular / WPF / mobile / API / worker / sync / import"] --> identity --> permission["permission on the resource"] --> decision --> save --> audit --> outbox
```
Mark what exists and what is added; the REPORT matches every arrow with the code after the work.

## 4. State diagram (T3: required for any reserve, deduct or return: stock, budget, advances, guarantees)
```mermaid
stateDiagram-v2
  [*] --> Reserved
  Reserved --> Deducted
  Reserved --> Released
  Deducted --> Returned
  Deducted --> PartlyCancelled
```
Shown to the owner before building. Each transition: who may do it, its BR, and its test.

## 5. Values fixed at execution (T4)
Which values the transaction stores, or which dated version it links to (price, tax rate, exchange rate, discount, payment terms). No historical document reads a current value.

## 6. The second road to the same result
Tick each with its test, or «لا ينطبق» and why: stale screen saved after the state changed · the same action from another screen / WPF / mobile / API / sync / import · another user, role, place or tenant on the same record · two concurrent requests, replay with and without the same key · a later step failing after an earlier one succeeded · every channel that could expose a hidden value (response, OpenAPI, export) · delegated or temporary rights and their expiry.

## 7. Contracts and signatures (verbatim)
<types, endpoints, events, SQL objects>

## 8. Allowed and forbidden files
Allowed: <by name>. Forbidden: everything else. Do not edit existing tests or expected values, do not add packages, do not run git push, and do not touch legacy/, .claude/, .github/workflows/, AGENTS.md, CLAUDE.md or the constitution. **Precedence:** if anything here conflicts, this list wins; stop and explain in the report.

## 9. Must pass (record each command with its real output)
`dotnet build Estr.sln -warnaserror` · unit · architecture (fitness functions) · integration through the heavy lock · golden cases · `node tools/openapi-codegen/build.mjs --check` when endpoints change · web lint/test/build when web changes · the new tests, each shown to fail before the change and pass after.

## 10. REPORT ends with four Arabic points
١. ما تغيّر وأين. ٢. أي قاعدة صارت مضمونة، وبأي اختبار. ٣. أي سيناريو اختُبر فعلًا، بالأمر والنتيجة. ٤. ما بقي غير متحقق منه، ولماذا.
