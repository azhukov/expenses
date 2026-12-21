# Spec Delta

## ADDED Requirements

### Requirement: Expense search sees only the caller's expenses

Expense search, and retrieving the lines behind chosen groups, SHALL consider only expense lines of purchases that belong to the caller. A group SHALL NOT exist, and its count and amounts SHALL NOT include anything, because of another user's lines. Category search is unaffected, since categories are shared.

#### Scenario: Another user's line is not found

- **WHEN** only `owner@example.com` has an expense described "KAFA BARCAFFE 200G"
- **AND** `friend@example.com` searches expenses for "coffee"
- **THEN** the result contains no group for "KAFA BARCAFFE 200G"

#### Scenario: A shared description counts only the caller's lines

- **WHEN** `owner@example.com` has 4 lines described "HLJEB" and `friend@example.com` has 1
- **AND** `friend@example.com` searches expenses for "hljeb"
- **THEN** the group for "HLJEB" counts 1 line
- **AND** retrieving its lines returns only `friend@example.com`'s line
