# Spec Delta

## ADDED Requirements

### Requirement: An export contains only the caller's purchases

An export SHALL contain the lines of the caller's purchases only, for whatever range is chosen. Another user's purchases SHALL NOT appear in it.

#### Scenario: Exporting everything as one of two users

- **WHEN** `owner@example.com` and `friend@example.com` each have purchases in October 2026
- **AND** `friend@example.com` exports without a range
- **THEN** the export contains the lines of `friend@example.com`'s purchases only
