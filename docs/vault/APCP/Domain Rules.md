# Domain Rules

Full normative rules: `docs/domain-model-rules.md`. Reference implementation: `M:\Zoran\code-refactoring-anemic-model\02-final`.

This note captures the key patterns and the anti-patterns they replace — use it as a quick check before writing any domain type.

---

## Value Objects — use `record` with init-property validation

```csharp
public record Slug(string Value)
{
    public string Value { get; init; } =
        Pattern.IsMatch(Value) ? Value
        : throw new ArgumentException("...", nameof(Value));
}
```

- Always `record`, never `class`
- Validate in the property initialiser using ternary `? :`, never in the constructor body
- Throw `ArgumentException` with `nameof(param)`
- All properties `init`, never `set`

---

## Typed IDs — every entity gets one, raw `Guid` never appears in domain signatures

```csharp
public record GroupId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("GroupId must be a non-empty GUID.", nameof(Id));
}
```

---

## State Machines — type hierarchies, NOT string/enum status fields

**Forbidden (anemic):**
```csharp
public class PhotoGroup
{
    public string StatusCode { get; private set; }   // "active" | "dormant" | "archived"
    public DateOnly? DormantSince { get; private set; }  // only valid when dormant
    public UtcTimestamp? ArchivedAt { get; private set; } // only valid when archived

    public void MarkDormant(DateOnly since) { StatusCode = "dormant"; DormantSince = since; }
}
```

**Correct:**
```csharp
public abstract class Group { /* shared properties */ }

public class ActiveGroup : Group
{
    public DormantGroup MarkDormant(DateOnly dormantSince) =>
        new DormantGroup(Id, Name, MemberThreshold, CreatedBy, CreatedAt, dormantSince);
}

public class DormantGroup : Group
{
    public DateOnly DormantSince { get; }   // always set — not nullable
    public ActiveGroup Reactivate() => new ActiveGroup(Id, Name, MemberThreshold, CreatedBy, CreatedAt);
    public ArchivedGroup Archive(MemberId by, UtcTimestamp at) => new ArchivedGroup(...);
}

public class ArchivedGroup : Group
{
    public DateOnly DormantSince { get; }   // carried from dormancy
    public MemberId ArchivedBy { get; }
    public UtcTimestamp ArchivedAt { get; }
    // No transition methods — terminal state
}
```

**Rules:**
- Each state is its own class
- State-specific data only exists on the state where it's valid (no nullable fields that only apply sometimes)
- Transition methods return a **new instance** of the target state — never mutate
- Terminal states have no transition methods — this is enforced at compile time
- Constructors for transition-target states are `internal` (only reachable via the transition)
- EF Core maps via TPH with the discriminator column matching the state name (`"active"`, `"dormant"`, `"archived"`)

---

## State-machine lookup tables are NOT needed

`group_status` and `proposal_status` DB tables were removed. The valid states are implied by the CLR type. No seed data required. No FK to a lookup table.

---

## Approval / Workflow hierarchies — same pattern as state machines

```csharp
public abstract class ReparentProposal { /* shared fields */ }

public class PendingReparentProposal : ReparentProposal
{
    public ApprovedReparentProposal Approve(MemberId by, UtcTimestamp at, string? notes = null) => new(...);
    public RejectedReparentProposal Reject(MemberId by, UtcTimestamp at, string? notes = null) => new(...);
}

public class ApprovedReparentProposal : ReparentProposal  // terminal — no Approve/Reject
{
    public MemberId ReviewedBy { get; }
    public UtcTimestamp ReviewedAt { get; }
    public string? ReviewNotes { get; }
}
```

---

## EF Core TPH configuration for type hierarchies

```csharp
builder.HasDiscriminator<string>("status_code")
    .HasValue<ActiveGroup>("active")
    .HasValue<DormantGroup>("dormant")
    .HasValue<ArchivedGroup>("archived");

// Derived-type properties in separate IEntityTypeConfiguration<T> classes:
builder.Entity<DormantGroup>().Property(g => g.DormantSince).HasColumnName("dormant_since");
```

**EF Core gotcha — WithMany must name the inverse collection:**
```csharp
// When GroupTaxonomy has a Group navigation AND Group has TaxonomyLinks collection,
// EF Core sees TWO relationships unless you connect them explicitly:
builder.HasOne(gt => gt.Group)
    .WithMany(g => g.TaxonomyLinks)   // must name the inverse
    .HasForeignKey(gt => gt.GroupId)
    .OnDelete(DeleteBehavior.Cascade);
```

**EF Core gotcha — HasDefaultValue fails with value-object converters:**
```csharp
// Wrong — EF Core can't convert int 15 to MemberThreshold at design time
.HasDefaultValue(15)

// Correct
.HasDefaultValueSql("15")
```

---

## Related

[[Domain Entities]] | [[EF Core Migrations Infrastructure]] | [[Groups Vertical]] | [[Taxonomy Vertical]]
