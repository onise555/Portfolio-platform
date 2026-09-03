# Who owns which answer

`BUILD-PLAN` task **D7**. Its own justification is the shortest one available:

> *Three mutually contradictory design systems appeared precisely because this did not exist.*

The rule has two halves. The first ranks **kinds** of source. The second says which **document**
owns which question.

---

## 1. Code beats generated beats written

| Rank | Kind | Examples | Why it wins |
|---|---|---|---|
| 1 | **Code** | The running assemblies, the migrations, the EF model | It is what actually executes. Everything else is a description of it |
| 2 | **Generated** | `VERIFICATION.md`, `/api/v1/public/architecture`, the OpenAPI document | Derived from code by a machine on every run. Can lag by one run; cannot be wrong on purpose |
| 3 | **Written** | `SPEC.md`, `ARCHITECTURE.html`, `SCHEMA.html`, `BUILD-PLAN.html`, this file | Written by a person, at one moment, and true only until the code moves |

**When they disagree, the code is right and the document is stale.** Not "needs discussion" —
stale. The document gets corrected, and if the disagreement was worth having, the reason gets
recorded in `SPEC-AUDIT.md`.

The exception is a plan document describing work that has not happened yet. That is not
disagreement; that is a plan. The distinction is whether the document is describing the present
or proposing a future.

### This is enforced, not remembered

`DocumentationRules` fails the suite when a stated count in `BACKEND-MAP.md` or `CLAUDE.md`
disagrees with the running system — endpoints, use cases, domain types, enums, aggregates, error
codes. That is `BUILD-PLAN` task **D8**, and its own note is worth keeping:

> *Drift found in five documents — one I created myself.*

The same happened again during the September 1st passes: the guardrail caught its own author's
drift more than ten times in a day. A rule that is only written down is a rule that has already
started failing.

---

## 2. Which document owns which question

| Question | Owner | Notes |
|---|---|---|
| **How is it built?** Layers, aggregates, storage shape, caching, concurrency, migrations | `ARCHITECTURE.html` | The newest plan document. Wins on every structural question |
| **What does it do?** Features, chapter by chapter | `SPEC.md` | The original specification. Still the only source for chapters ARCHITECTURE merely cites — §3, §4, §10, §17, §18, §19, §20, §22, §23 |
| **In what order do we build it?** | `BUILD-PLAN.html` | 88 atomic tasks, S0–S7, each with a verification condition |
| **What exists, by name and count?** | `INVENTORY.html`, `FIELD-REFERENCE.html` | Useful as checklists: seven facets, eight blocks |
| **What was the data model meant to be?** | `SCHEMA.html` | A record of intent. **Superseded by ARCHITECTURE where they disagree** |
| **What is actually done?** | `SPEC-AUDIT.md` | Not a plan. A verified ledger of four audit passes |
| **What runs, and does it pass?** | `VERIFICATION.md`, `/api/v1/public/architecture` | Generated. Never edited by hand |

`BACKEND-MAP.md` is written but machine-checked — a hybrid, and the reason its numbers can be
trusted at all.

---

## 3. The conflicts that exist today, and how they resolve

**`SCHEMA.html` names four tables that are not tables.** `MEDIAVARIANTS`, `THREADEVIDENCE` and
`MEDIACOLLECTIONITEMS` are JSON on their parent; `IDEMPOTENCYKEYS` is `IdempotencyRecords` with a
composite `(ActorId, Key)` key, because SCHEMA's `Key` alone collides when two callers both choose
`1`. ARCHITECTURE's *"JSON stays the source, an index stands beside it"* wins, and the five
projection tables are that index.

**`SCHEMA.html` never defines `PORTFOLIOS` as a table.** It draws six relationships from it and
lists no columns. The table exists and is correct; the omission is a documentation gap, not a
decision.

**`SPEC.md`'s header is out of date.** It says .NET 9/10, MediatR and multi-tenant. The code is
.NET 8, CQRS is hand-rolled (ADR-2), and the deployment is single-tenant. ARCHITECTURE revised all
three and says so; the header was never updated.

**The v1 line was crossed deliberately.** ARCHITECTURE excludes the AI agent, visitor
intelligence, Telegram, email infrastructure and the assistant from v1. All five were built anyway
on the owner's explicit instruction to leave nothing open. Being ahead of the line is not a
violation of it — the line says what must ship, not what may exist.

---

## 4. The practical rule

> **One question, one document.** Structure → ARCHITECTURE. Behaviour → SPEC. Order →
> BUILD-PLAN. Reality → the code, and the generated artifacts that read it.
>
> When a written document disagrees with the code, the document is stale. Fix it, and record why
> in `SPEC-AUDIT.md` if the disagreement taught anything.
