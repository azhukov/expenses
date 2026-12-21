# ledger-search Specification

## Purpose

Lets a caller, normally an assistant answering spend questions, find recorded expenses and categories by what they mean rather than by how a receipt spelled them, across languages and abbreviations.

## Requirements

### Requirement: Text is matched by meaning as well as by spelling

The system SHALL match a search query against expense descriptions, categories and merchants both by meaning and by the existing accent- and typo-tolerant spelling match, and SHALL rank one list from both. A query in one language SHALL be able to match text written in another.

#### Scenario: A question in English finds a line printed in Montenegrin

- **WHEN** an expense with the description "KAFA BARCAFFE 200G" has been made searchable by meaning
- **AND** expenses are searched for "coffee"
- **THEN** the result includes the group for "KAFA BARCAFFE 200G"

#### Scenario: An abbreviation is still found by spelling

- **WHEN** an expense with the description "JOG.IMLEK 1,5L" exists
- **AND** expenses are searched for "jog.imlek"
- **THEN** the result includes the group for "JOG.IMLEK 1,5L"

### Requirement: Matching ignores case, accents and spacing

Texts that differ only in letter case, accents, surrounding whitespace or runs of internal whitespace SHALL be treated as the same text for matching and grouping. The stored text of an expense, merchant or category SHALL NOT be changed by this.

#### Scenario: Two spellings form one group

- **WHEN** one expense is described "Kafa  Barcaffe 200g" and another "KAFA BARCAFFE 200G"
- **AND** expenses are searched for "coffee"
- **THEN** both lines are counted in a single group
- **AND** each expense still reads as it was recorded

### Requirement: Recording never depends on search

Recording, confirming and editing purchases SHALL NOT wait for, or fail because of, making text searchable by meaning. New text SHALL become searchable by meaning eventually, without any caller action. Until then it SHALL be findable by spelling.

#### Scenario: A purchase is recorded while meaning search is unavailable

- **WHEN** a purchase is recorded while text cannot be made searchable by meaning
- **THEN** the purchase is recorded exactly as it would be otherwise

#### Scenario: A new line becomes searchable by meaning

- **WHEN** a purchase with the line "MLIJEKO 2.8% 1L" is recorded
- **AND** the system has since had time to make new text searchable
- **THEN** a search for "milk" includes that line's group

#### Scenario: A new line is found by spelling before that

- **WHEN** a purchase with the line "MLIJEKO 2.8% 1L" has just been recorded
- **AND** expenses are searched for "mlijeko"
- **THEN** the result includes that line's group

### Requirement: Search degrades to spelling when meaning is unavailable

When the system cannot match by meaning, every search SHALL still answer, using spelling alone, and SHALL NOT report an error for that reason. The system's readiness SHALL report that meaning search is unavailable without reporting the system as not ready.

#### Scenario: Searching without meaning search

- **WHEN** meaning search is unavailable
- **AND** expenses are searched for "mlijeko"
- **THEN** groups whose text matches "mlijeko" by spelling are returned without error

#### Scenario: Readiness reports the degradation

- **WHEN** meaning search is unavailable
- **THEN** the readiness check reports the system ready and names meaning search as unavailable

### Requirement: Expense search returns groups of identical text

An expense search SHALL return groups of expenses that share one description, ranked most relevant first. Each group SHALL carry the description as most often recorded, a relevance score, the number of lines, their total amount, the category codes in use, and the first and last dates on which a line in it occurred.

#### Scenario: A repeated product is one group

- **WHEN** "KAFA BARCAFFE 200G" was bought on six purchases at 3.20 each
- **AND** expenses are searched for "coffee"
- **THEN** one group for it reports 6 lines totalling 19.20

#### Scenario: Groups are ranked by relevance

- **WHEN** expenses are searched for "coffee"
- **THEN** the groups are ordered from most to least relevant
- **AND** each group carries its relevance score

### Requirement: Expense search can be bounded by date

An expense search SHALL accept an optional inclusive range of occurrence dates, and SHALL apply it to lines before grouping, so that counts, totals and dates cover only the range. A range whose start is after its end SHALL be rejected.

#### Scenario: Totals cover only the requested range

- **WHEN** "KAFA BARCAFFE 200G" was bought twice in September and three times in October
- **AND** expenses are searched for "coffee" from 1 October to 31 October
- **THEN** its group reports 3 lines and dates within October only

#### Scenario: An inverted range is rejected

- **WHEN** expenses are searched with a start date after the end date
- **THEN** the search is rejected and names the range as the problem

### Requirement: Expense search returns a bounded number of groups

An expense search SHALL return at most the number of groups requested, 20 when none is requested, and SHALL reject a requested number below 1 or above 100. The system SHALL NOT apply a relevance cutoff of its own beyond that number.

#### Scenario: The default size

- **WHEN** expenses are searched without a size
- **THEN** at most 20 groups are returned

#### Scenario: A size out of bounds

- **WHEN** expenses are searched with a size of 0 or 101
- **THEN** the search is rejected

### Requirement: The lines behind chosen groups can be retrieved

The system SHALL return the individual expense lines for one or more given description texts, optionally within an inclusive date range. Each line SHALL carry its purchase, occurrence date, merchant, amount, quantity, unit and category. Texts SHALL be matched as in grouping, ignoring case, accents and spacing.

#### Scenario: Lines for a chosen group

- **WHEN** the lines for "KAFA BARCAFFE 200G" are requested from 1 October to 31 October
- **THEN** each October line with that description is returned with its purchase and date

#### Scenario: No texts named

- **WHEN** lines are requested without any text
- **THEN** the request is rejected

### Requirement: Categories can be searched by meaning

The system SHALL return the categories nearest a query, ranked most relevant first, each with its code, name, parent code and relevance score. Inactive categories SHALL be excluded unless asked for. A category's synonyms SHALL count towards its match.

#### Scenario: A product word finds its category

- **WHEN** the category DAIRY carries the synonyms "mlijeko, jogurt, sir, jaja"
- **AND** categories are searched for "jogurt"
- **THEN** DAIRY is among the results

#### Scenario: Retired categories are left out

- **WHEN** a category has been deactivated
- **AND** categories are searched for its name
- **THEN** it is not returned unless inactive categories are requested

### Requirement: A search needs something to search for

Every search SHALL reject a query that is empty or only whitespace.

#### Scenario: An empty query

- **WHEN** expenses or categories are searched for "   "
- **THEN** the search is rejected and says that a query is required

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
