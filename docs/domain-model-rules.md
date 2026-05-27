# Domain Model Rules

These rules govern how domain objects are written in this codebase. They are derived from the reference implementation in `code-refactoring-anemic-model` and are tailored to the types defined in the Ubiquitous Language. They are normative — pull requests that violate them should be corrected before merge.

---

## 1. Core Philosophy

**Make illegal states unrepresentable.**

If a combination of properties could be invalid, the type system must make it impossible — not just a convention or a runtime check. The goal is to write code where a value that compiles is a value that is correct.

Three mechanisms achieve this:

1. **Value Objects** — primitives that carry their own invariants.
2. **Type Hierarchies for State** — each state is its own class; invalid transitions are compile errors.
3. **Validation at Construction** — no object can exist in an invalid state; every invariant is enforced in the constructor.

---

## 2. Value Objects

### Rule 2.1 — Use `record` for all value objects

Value objects are immutable, equality-by-value types. Use C# `record` (not `class`) so equality, hashing, and `ToString` are generated correctly without boilerplate.

```csharp
// Correct
public record PostId(Guid Id) { ... }

// Wrong — class requires manual equality
public class PostId { public Guid Id { get; init; } }
```

### Rule 2.2 — Validate in property initialisers using a ternary expression

Place validation directly in the property initialiser. Use the ternary pattern: `condition ? value : throw`. Do not use constructors for validation logic.

```csharp
public record Alias(string Value)
{
    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Length <= 50 ? Value.Trim()
        : throw new ArgumentException("Alias must be between 1 and 50 non-whitespace characters.", nameof(Value));
}
```

### Rule 2.3 — Use `ArgumentException` for construction failures

Construction-time validation failures throw `ArgumentException` with a human-readable message and the `nameof` of the parameter. Do not use custom exception types for value object invariants.

### Rule 2.4 — Use `init` accessors, not `set`

Value objects are immutable. All properties must use `init`, never `set`. If a property needs to be updated, create a new instance.

### Rule 2.5 — Cross-property validation belongs in the property that depends on another

When one property's validity depends on another, validate in the dependent property's initialiser.

```csharp
// Score validity depends on type (technical/subjective rules may diverge)
public record CritiqueScore(int Value, CriteriaDimension Dimension)
{
    public int Value { get; init; } =
        Value is >= 0 and <= 10 ? Value
        : throw new ArgumentException("Score must be between 0 and 10.", nameof(Value));
}
```

---

## 3. Identity Types

### Rule 3.1 — Every entity has a typed ID; raw `Guid` is never used in domain signatures

Create a dedicated record for every entity's identifier. This prevents passing a `PostId` where a `MemberId` is expected — the compiler catches it.

| Domain Concept | Identity Type |
|---|---|
| Member | `MemberId` |
| Group | `GroupId` |
| Post | `PostId` |
| Taxonomy Node | `TaxonomyNodeId` |
| Critique | `CritiqueId` |
| Event | `EventId` |
| Shoot Invite | `ShootInviteId` |

### Rule 3.2 — Identity types validate non-empty GUIDs

```csharp
public record MemberId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("MemberId must be a non-empty GUID.", nameof(Id));
}
```

Identical pattern for every identity type — copy verbatim, changing only the type name and message.

### Rule 3.3 — Never expose raw `Guid` in method parameters or return types within the domain layer

```csharp
// Correct
public Transfer AddApproval(MemberId approver) { ... }

// Wrong
public Transfer AddApproval(Guid approverId) { ... }
```

---

## 4. Validated Primitives

Primitive obsession is an anemic model smell. Wrap every domain-significant primitive.

### Reference table for this platform

| Concept | Wrapped Type | Key Invariants |
|---|---|---|
| Display name | `Alias` | Non-empty, ≤ 50 chars, trimmed |
| Taxonomy path | `TaxonomyPath` | Non-empty, starts with `/`, lowercase, segments separated by `/` |
| URL-safe identifier | `Slug` | Non-empty, lowercase, alphanumeric and hyphens only, no leading/trailing hyphens |
| Blob storage reference | `BlobId` | Non-empty string |
| Score on a criterion | `CritiqueScore` | Integer 0–10 inclusive |
| Member threshold | `MemberThreshold` | Positive integer (≥ 1) |
| UTC point in time | `UtcTimestamp` | `DateTime.Kind == DateTimeKind.Utc` |
| Days below threshold | `DormancyDuration` | Non-negative integer |

### Example

```csharp
public record Slug(string Value)
{
    private static readonly Regex _valid = new(@"^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.Compiled);

    public string Value { get; init; } =
        _valid.IsMatch(Value ?? string.Empty) ? Value
        : throw new ArgumentException("Slug must be lowercase alphanumeric with hyphens, no leading or trailing hyphens.", nameof(Value));
}

public record UtcTimestamp(DateTime Value)
{
    public DateTime Value { get; init; } =
        Value.Kind == DateTimeKind.Utc ? Value
        : throw new ArgumentException("Timestamp must be UTC.", nameof(Value));
}

public record CritiqueScore(int Value)
{
    public int Value { get; init; } =
        Value is >= 0 and <= 10 ? Value
        : throw new ArgumentException("Critique score must be between 0 and 10.", nameof(Value));
}
```

---

## 5. State Machines as Type Hierarchies

### Rule 5.1 — Never use an enum to represent a state machine

Enums allow any combination of data and state, making illegal states possible. Replace every state enum with a class per state.

```csharp
// Wrong
public class Group
{
    public GroupStatus Status { get; private set; }  // Active, Dormant, Archived
    public DateTime? DormantSince { get; private set; }  // only valid in Dormant
    public DateTime? ArchivedAt { get; private set; }    // only valid in Archived
}

// Correct — each state is its own type
public abstract class Group { ... }
public class ActiveGroup : Group { ... }
public class DormantGroup : Group { public UtcTimestamp DormantSince { get; } ... }
public class ArchivedGroup : Group { public UtcTimestamp ArchivedAt { get; } public MemberId ArchivedBy { get; } ... }
```

### Rule 5.2 — State-specific operations only exist on the types where they are valid

Do not add guard clauses. Remove the method from types where it should not be called.

```csharp
// Correct — compiler prevents calling MarkDormant on a DormantGroup
public class ActiveGroup : Group
{
    public DormantGroup MarkDormant(UtcTimestamp since) =>
        new DormantGroup(Id, Name, TaxonomyLinks, MemberThreshold, since);
}

public class DormantGroup : Group
{
    public ActiveGroup Reactivate() =>
        new ActiveGroup(Id, Name, TaxonomyLinks, MemberThreshold);

    public ArchivedGroup Archive(MemberId archivedBy, UtcTimestamp at) =>
        new ArchivedGroup(Id, Name, TaxonomyLinks, MemberThreshold, DormantSince, at, archivedBy);
}

// ArchivedGroup has no transition methods — it is terminal
public class ArchivedGroup : Group { }
```

### Rule 5.3 — State transitions return a new instance; they never mutate

```csharp
// Correct
public DormantGroup MarkDormant(UtcTimestamp since) =>
    new DormantGroup(...);

// Wrong
public void MarkDormant(UtcTimestamp since)
{
    Status = GroupStatus.Dormant;
    DormantSince = since;
}
```

### Rule 5.4 — Use pattern matching at call sites to handle state-specific transitions

```csharp
group = group switch
{
    ActiveGroup active when BelowThresholdFor90Days(active) => active.MarkDormant(now),
    DormantGroup dormant when HasNewGroupAdmin(dormant) => dormant.Reactivate(),
    _ => group
};
```

### State machines in this platform

| Domain Concept | States | Terminal State(s) |
|---|---|---|
| **Group lifecycle** | `ActiveGroup`, `DormantGroup` | `ArchivedGroup` |
| **Reparent Proposal** | `PendingReparentProposal` | `ApprovedReparentProposal`, `RejectedReparentProposal` |
| **Post visibility** | `MemberOnlyPost`, `PublicPost` | — (reversible) |
| **Critique on a Post** | `NoCritiquePost`, `CritiqueRequestedPost`, `CritiquedPost` | — |

---

## 6. Approval / Workflow Hierarchies

The four-eyes approval pattern from the reference project applies anywhere two or more parties must act in sequence. Model it as a standalone type hierarchy — not as fields on the aggregate.

### Example for Reparent Proposals

```csharp
public abstract record ReparentProposalState;

public interface IOpenProposal
{
    ReparentProposalState Approve(MemberId reviewer, UtcTimestamp at);
    ReparentProposalState Reject(MemberId reviewer, string notes, UtcTimestamp at);
}

public record PendingReparentProposal(
    TaxonomyNodeId NodeId,
    TaxonomyNodeId ProposedParentId,
    MemberId ProposedBy,
    UtcTimestamp ProposedAt) : ReparentProposalState, IOpenProposal
{
    public ReparentProposalState Approve(MemberId reviewer, UtcTimestamp at) =>
        new ApprovedReparentProposal(NodeId, ProposedParentId, ProposedBy, ProposedAt, reviewer, at);

    public ReparentProposalState Reject(MemberId reviewer, string notes, UtcTimestamp at) =>
        new RejectedReparentProposal(NodeId, ProposedBy, ProposedAt, reviewer, notes, at);
}

// Terminal states — no further transitions
public record ApprovedReparentProposal(...) : ReparentProposalState;
public record RejectedReparentProposal(...) : ReparentProposalState;
```

---

## 7. Aggregates

### Rule 7.1 — Aggregates are classes (not records), with private setters

Aggregates have identity and lifecycle; they are not compared by value. Use `class` with all properties having `private set`.

```csharp
public class ActiveGroup : Group
{
    public GroupId Id { get; private set; }
    public Alias Name { get; private set; }
    public MemberThreshold MemberThreshold { get; private set; }
    // ...
}
```

### Rule 7.2 — Aggregates validate their own invariants in the constructor

All parameters are typed; no raw primitives. Constructor body validates cross-argument invariants.

```csharp
public ActiveGroup(GroupId id, Alias name, MemberThreshold threshold)
{
    // No null checks needed — typed parameters can't be null-constructed
    Id = id;
    Name = name;
    MemberThreshold = threshold;
}
```

### Rule 7.3 — Private or internal constructors for state transition results

Constructors that produce a state reached only via a transition should be `internal` or `private`. Never let callers construct `ArchivedGroup` directly — it must come from `DormantGroup.Archive()`.

```csharp
public class ArchivedGroup : Group
{
    internal ArchivedGroup(GroupId id, Alias name, ...) { ... }
}
```

### Rule 7.4 — An aggregate never exposes collections directly

Return `IReadOnlyList<T>`, never `List<T>`. Callers must use domain methods to modify.

---

## 8. Domain Interfaces and Infrastructure

### Rule 8.1 — The domain layer defines interfaces; infrastructure implements them

When the domain needs an external capability (looking up a taxonomy node, checking group membership counts), define an interface in the domain project. Infrastructure projects provide implementations.

```csharp
// Domain project
public interface ITaxonomyNodeRepository
{
    TaxonomyNode? GetById(TaxonomyNodeId id);
    IReadOnlyList<TaxonomyNode> GetAncestors(TaxonomyNodeId id);
}

// Infrastructure project
public class PostgresTaxonomyNodeRepository : ITaxonomyNodeRepository { ... }
```

### Rule 8.2 — Domain objects have no dependency on infrastructure types

No EF Core attributes, no Azure SDK types, no ASP.NET types inside `Models/`. The domain model compiles standalone without any infrastructure dependency.

---

## 9. What Is Forbidden

These patterns are symptoms of an anemic model. Reject them in code review.

| Forbidden Pattern | Why | Use Instead |
|---|---|---|
| `string Currency`, `string Alias` | Unvalidated; wrong value accepted silently | Validated value objects (`Alias`, `Slug`) |
| `Guid MemberId` in domain method signatures | No type safety; `GroupId` accepted where `MemberId` expected | Typed IDs (`MemberId`, `GroupId`) |
| `DateTime ExecutedAt` | Timezone unknown; UTC not enforced | `UtcTimestamp` |
| `GroupStatus Status` enum | Allows data valid for Archived to exist on Active | Type hierarchy (`ActiveGroup`, `DormantGroup`, `ArchivedGroup`) |
| `int Score` for critique | 0–10 not enforced; 42 compiles | `CritiqueScore` |
| `DateTime? DormantSince` on an entity that may be Active | Nullable field exists only in one state | Move field to `DormantGroup` only |
| Status guard clauses: `if (Status != Active) throw` | Business rule hidden in a service, not the type | Remove the method from non-applicable types |
| Public setters on aggregate properties | External code can put aggregate into invalid state | `private set` or `init` on all aggregate properties |
| Validation in a service or controller | Invalid objects can be constructed and passed around | Validate in the constructor; rely on the type being valid |
| Mutating transitions: `group.Status = Dormant` | Bypasses invariants | Transition methods returning new instances |

---

## 10. Summary Checklist

Before submitting a domain type for review, verify:

- [ ] Primitives (`string`, `int`, `Guid`, `DateTime`) wrapped in domain value objects wherever they carry domain meaning
- [ ] All value objects are `record` types with `init` properties
- [ ] Validation is in property initialisers using the ternary pattern, throwing `ArgumentException`
- [ ] No raw `Guid` in method signatures — typed IDs only
- [ ] All `DateTime` values are `UtcTimestamp`
- [ ] State machines are type hierarchies, not enums with nullable fields
- [ ] State-transition methods only exist on types for which the transition is valid
- [ ] Transition methods return a new instance; they do not mutate
- [ ] Terminal states have no transition methods
- [ ] Aggregate properties have `private set`
- [ ] Domain project has no reference to infrastructure assemblies
- [ ] External capabilities are expressed as domain interfaces, not concrete types
