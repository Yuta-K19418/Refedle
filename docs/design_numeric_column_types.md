# Design: Numeric Column Types (WholeNumber and FloatingPoint)

## ADR: Keep the numeric types split into WholeNumber and FloatingPoint

### Context

There are two column types for numbers: `WholeNumber` for integers and `FloatingPoint` for decimals. We considered whether these two could be unified into a single `Number` type.

### Decision

Do not unify them. `WholeNumber` and `FloatingPoint` stay separate.

### Rationale

Unifying them would lose the following:

- Precision of large integers. Because values would be held as double-precision floating-point values, a large integer such as 9007199254740993 (2^53 + 1) could no longer be represented exactly.
- The visible distinction between columns. The header and other places could no longer show whether a column is an integer column or a decimal column.
- Compatibility with saved recipes. Recipes record type names, so removing a type could make old recipes unreadable.

On the other hand, unifying them would only gain "one fewer type and slightly simpler code," which is small compared with what would be lost.

### Rejected Alternatives

- **Unify `WholeNumber` and `FloatingPoint` into a single `Number` type.** Rejected for the reasons above.

### Consequences

- `WholeNumber` and `FloatingPoint` remain. The code keeps handling integers and decimals separately.
- Places that rely on the type distinction (header display, loading saved recipes, and so on) keep working as they are.

## ADR: Consolidate numeric parsing in one place and unify the handling of whitespace and similar cases

### Context

Numeric parsing was scattered across seven places, and each place handled values slightly differently. For example, only CSV type inference removed whitespace around a value, so a value with a full-width space was a number in some places and not in others.

### Decision

- Consolidate numeric parsing into `NumericParser`, a static class directly under the Engine's IO namespace.
- Unify the parsing styles everywhere to `Integer` and `Float | AllowThousands`. Full-width spaces and non-breaking spaces are not supported.
- Remove the `Trim` (the removal of surrounding whitespace) from CSV type inference. It is removed not only from numeric inference but also from Boolean and Timestamp inference.
- Unify the decimal detection in JSON Lines type inference to parsing as a double. `1e5` becomes `FloatingPoint`, and integers that exceed int64 also become `FloatingPoint`.
- A value outside the double range, such as `1e999`, becomes `FloatingPoint` as Infinity.

### Rationale

- With the parsing rules gathered in one place, discrepancies between places no longer occur.
- Specifying the whitespace styles in detail (for example, forbidding only surrounding whitespace) is not worth the implementation effort, and values with whitespace remain a rare case.
- `Trim` is removed. The policy is not to give special handling to full-width spaces and similar characters, and `Trim` was such special handling. For Boolean and Timestamp, it was never needed, because the library parsing allows surrounding whitespace and works without `Trim`.
- The decimal detection in JSON Lines is unified to parsing as a double to align with how CSV handles values. In CSV, `1e5` becomes `FloatingPoint`, but JSON Lines decided only by whether a dot was present, so the same value got a different type depending on the file format.
- Reading out-of-range values such as `1e999` as Infinity matches how other tools handle them. In Python (used by VisiData), qsv, and .NET, an out-of-range value in exponent notation is read as Infinity.

### Rejected Alternatives

- **Unify classification and writing into a single method.** Rejected because the callers need different things: classification needs only "whether it is a number," while writing needs "the value itself." What can be unified is fixing the styles and the culture.
- **Make Boolean and Timestamp values with non-ASCII whitespace Text.** Rejected because the parsing side itself allows Unicode whitespace, and the application does not give it special handling.

### Consequences

- In CSV, numbers with a full-width space or a non-breaking space are no longer inferred as numbers.
- In JSON Lines, `1e5` becomes `FloatingPoint`. Conversely, a value that contains a dot but cannot be read as a double becomes Text.
- Removing `Trim` does not change the behavior of Boolean and Timestamp (because the parsing side itself allows Unicode whitespace). As a result, numbers and Boolean/date values still handle whitespace differently.
