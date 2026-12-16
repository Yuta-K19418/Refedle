# Design: Typed Equality in Number and Timestamp Filters

## ADR 1: In Number / Timestamp filters, Equals / NotEquals excludes row values that cannot be read as the type

### Context

Equals / NotEquals always compared as text, regardless of the ComparisonType. Ordering comparisons compare Number as a numeric value and Timestamp as an instant, so only equality was treated differently. This divergence is fixed so that the Equals / NotEquals of Number and Timestamp also compare by the type. As a result, how to handle a row value that cannot be read as the type (such as `abc` for a Number filter) must be decided. Equals is false under either handling, so only NotEquals differs between the two.

### Options Considered

- Option A: Exclude them. Unreadable rows are not included in the results of either Equals or NotEquals (Pros: The handling matches ordering comparisons. It also matches the existing policy of excluding rows that cannot be read as the declared type / Cons: The results of Equals and NotEquals combined do not cover all rows)
- Option B: Keep them. NotEquals includes unreadable rows in the results (Pros: The current NotEquals results do not change / Cons: Even though Equals compares by the type, only the handling of unreadable rows remains a leftover of text comparison and is inconsistent across operators)

### Decision

Option A is adopted. In Number / Timestamp filters, when the row value cannot be read as the type, the row is excluded from the results in both Equals and NotEquals.

### Rationale

To align the handling with ordering comparisons. With Option B, the handling of unreadable rows would differ from operator to operator.

### Consequences

- In the NotEquals of Number / Timestamp filters, unreadable rows that appeared in the results until now no longer appear.
- The results of Equals and NotEquals combined do not cover all rows. Unreadable rows appear in neither result.
- Text filters do not change.

## ADR 2: In Timestamp filters, Equals / NotEquals compares date-only values as the instant of midnight UTC

### Context

The Equals / NotEquals of Number and Timestamp will compare by the type, following the ComparisonType. Timestamp ordering comparisons compare values as instants, and read values without an offset as UTC. Therefore, a date-only value such as `2026-01-01` becomes the instant `2026-01-01T00:00:00Z`. For Equals as well, whether to treat a date-only value as this instant or to regard it as equal to the whole day must be decided.

### Options Considered

- Option A: Compare as an instant. A date-only value is treated as midnight UTC (Pros: The reading is the same as ordering comparisons, so equality and ordering do not diverge. The behavior matches .NET, the major SQLs (PostgreSQL / SQL Server / MySQL), KQL, and the `==` of pandas / Cons: On a column that holds dates and times, even Equals `2026-01-01` matches only the rows at exactly midnight)
- Option B: If the filter value is date-only, Equals / NotEquals regard it as equal to the whole day (Pros: The rows of that day can be narrowed down intuitively / Cons: Ordering comparisons remain at midnight, so rows can match `Equals 2026-01-01` but not `<= 2026-01-01`. Which time zone bounds the day must also be decided. No tool that makes only Equals date-based was found)

### Decision

Option A is adopted. In the Equals / NotEquals of Timestamp filters, date-only values are compared as the instant of midnight UTC.

### Rationale

To use the same reading as ordering comparisons and keep equality and ordering from diverging. The behavior also matches many tools. Option B gives only Equals a special meaning and creates a divergence from ordering comparisons.

### Consequences

- On a column that holds dates and times, `Equals 2026-01-01` matches only the rows at `2026-01-01T00:00:00Z`.
- To narrow down the whole day, stack the filters `>= 2026-01-01` and `< 2026-01-02`.

## ADR 3: In Number filters, Equals / NotEquals compares by the same rule as ordering, switching between integer and floating point

### Context

The Equals / NotEquals of Number will compare as numeric values. Ordering comparisons compare as an integer (long) when both the row value and the filter value are integers, and as a floating point (double) otherwise. Because a double cannot exactly represent integers beyond 2^53 (9007199254740992), when compared as double, `9007199254740993` and `9007199254740992` become equal. It must be decided which of the two rules Equals compares by.

### Options Considered

- Option A: Use the same rule as ordering comparisons. Compare as long when both values are integers, and as double otherwise (Pros: Integers within the range of long are judged correctly. The rule is the same as ordering comparisons, so Equals and `>=` / `<=` do not diverge / Cons: When one side is written in a decimal or exponent form such as `9007199254740992.0`, the comparison is as double, so large values beyond 2^53 can be judged incorrectly. The same applies to integers beyond the range of long)
- Option B: Always compare as double (Pros: The rule is simple / Cons: Integers beyond 2^53 cannot be distinguished. It diverges from ordering comparisons, and two values for which `>` holds also match on Equals)

### Decision

Option A is adopted. In the Equals / NotEquals of a Number filter, the comparison uses long when both the row value and the filter value are integers, and double otherwise.

### Rationale

To align the rule with ordering comparisons and keep equality and ordering from diverging. With Option B, large integers cannot be distinguished, and it also diverges from ordering comparisons.

### Consequences

- Equals / NotEquals and ordering comparisons now compare by the same rule, so the results do not diverge.
- For large values beyond 2^53 where one side is written in a decimal or exponent form, or for integers beyond the range of long, the comparison is as double and can be judged incorrectly. This is accepted, and nothing is done about it for now.

## ADR 4: In Number filters, a row whose value is NaN is excluded by any operator, including Equals / NotEquals

### Context

It was decided that the Equals / NotEquals of Number compares as numeric values, and that row values that cannot be read as the type are excluded by any operator. However, when reading a row value as a number, `NaN` is accepted as a special floating point meaning "not a number", so `NaN` does not fall under unreadable values. `NaN` is not equal to anything and no ordering holds either, so it is excluded by ordering comparisons and Equals, but on NotEquals "not equal" holds and the row remains in the results. In CSV, missing values are often written out as `NaN`, so they can appear in a Number column. Note that Number filter values do not accept `NaN` or `Infinity`, due to the check at creation time.

### Options Considered

- Option A: Exclude by any operator when the row value is `NaN` (Pros: It gives the same handling as unreadable values, so NotEquals does not diverge from ordering comparisons. It is the same idea as not accepting `NaN` as a filter value / Cons: One additional check is needed)
- Option B: Keep it as is (Pros: No additional check is needed / Cons: Only NotEquals keeps the `NaN` rows, so the handling differs across operators)

### Decision

Option A is adopted. In a Number filter, when the row value is `NaN`, the row is excluded from the results by any operator, including Equals / NotEquals.

### Rationale

A comparison with `NaN` is meaningless, and for that reason the filter value side does not accept `NaN` either. Since `NaN` cannot be entered as a Number filter value, there was no way to extract `NaN` rows with a Number filter in the first place, so excluding them causes no problem. With Option B, only NotEquals is handled differently.

### Consequences

- In the NotEquals of a Number filter, `NaN` rows no longer appear in the results.
- To extract `NaN` rows, use `Equals NaN` with a Text filter.
- `Infinity` and `-Infinity` are still compared as numbers for which ordering holds, as before.
