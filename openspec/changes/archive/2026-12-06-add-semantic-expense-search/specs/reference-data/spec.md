# Spec Delta

## MODIFIED Requirements

### Requirement: Merchants can be listed and searched

The system SHALL allow listing merchants, by default active entries only and optionally including inactive ones. The system SHALL allow searching merchants by name in a way that tolerates accents and character-level differences, and the search SHALL consider both dictionary names and the verbatim merchant text retained on purchases. The search SHALL also match by meaning, so that a description of a kind of shop finds merchants of that kind, and SHALL rank spelling and meaning matches in one list.

#### Scenario: Default listing

- **WHEN** merchants are listed without options
- **THEN** only active merchants are returned

#### Scenario: Accent-tolerant search

- **WHEN** merchants are searched for a name written without its accents
- **THEN** the accented merchant is returned

#### Scenario: Search finds an unmatched merchant

- **WHEN** a purchase retains verbatim merchant text that matched no dictionary entry
- **AND** a search is made for that text
- **THEN** the purchase is found

#### Scenario: A kind of shop finds its merchants

- **WHEN** the merchant "Apoteka BENU" has been made searchable by meaning
- **AND** merchants are searched for "pharmacy"
- **THEN** "Apoteka BENU" is among the results

#### Scenario: An unmatched merchant is found by meaning

- **WHEN** a purchase retains the verbatim merchant text "MONTEFARM APOTEKA 12" that matched no dictionary entry
- **AND** that text has been made searchable by meaning
- **AND** merchants are searched for "pharmacy"
- **THEN** the purchase is found

## ADDED Requirements

### Requirement: Categories carry synonyms used for matching

Each seeded category SHALL carry a short list of synonyms in the language receipts are printed in, used only to match searches to the category. Synonyms SHALL NOT be shown wherever a category is listed or returned, and SHALL NOT be accepted in place of a category code. A user-created category SHALL have no synonyms.

#### Scenario: Seeded categories have synonyms

- **WHEN** the dictionaries have been seeded
- **THEN** the category DAIRY carries synonyms including "mlijeko"

#### Scenario: Synonyms are not displayed

- **WHEN** categories are listed
- **THEN** no listed category carries its synonyms

#### Scenario: A synonym is not a code

- **WHEN** an expense line names the category "mlijeko"
- **THEN** the line is rejected as naming no known category

#### Scenario: Reseeding keeps the synonyms

- **WHEN** the seed is applied a second time
- **THEN** each seeded category carries the same synonyms as after the first time
