# Spec Delta

## ADDED Requirements

### Requirement: A person's review moves a purchase to Reviewed

A purchase in NeedsReview SHALL move to Reviewed when it is revised, or when it is marked as reviewed without being changed. Marking a purchase already in Reviewed SHALL succeed and change nothing. Marking a purchase in any other state, or with no extraction state, SHALL be rejected with a report of its current state. Revising a purchase in any state other than NeedsReview SHALL leave its state as it was.

#### Scenario: Revising a purchase that needs review

- **WHEN** a purchase in NeedsReview is revised
- **THEN** its extraction state is Reviewed

#### Scenario: Marking reviewed without changes

- **WHEN** a purchase in NeedsReview is marked as reviewed
- **THEN** its extraction state is Reviewed
- **AND** its occurrence, amount, merchant and expenses are unchanged

#### Scenario: Marking reviewed twice

- **WHEN** a purchase already in Reviewed is marked as reviewed
- **THEN** the request succeeds and nothing changes

#### Scenario: Marking a purchase that is not awaiting review

- **WHEN** a purchase in Extracted is marked as reviewed
- **THEN** the request is rejected and reports that the purchase is in Extracted

#### Scenario: Revising an extracted purchase

- **WHEN** a purchase in Extracted is revised
- **THEN** its extraction state is still Extracted

#### Scenario: Revising a purchase without a receipt

- **WHEN** a purchase carrying neither a receipt image nor a fiscal identity is revised
- **THEN** it still reports no extraction state

### Requirement: A reviewed purchase stays reviewed through a re-run

Re-running extraction for a purchase in Reviewed SHALL replace its unconfirmed candidates as any re-run does, and SHALL leave its extraction state as Reviewed, since the state describes expenses a person has checked and a re-run does not alter them.

#### Scenario: Re-running a reviewed purchase

- **WHEN** extraction is re-run for a purchase in Reviewed and the new reading would be NeedsReview
- **THEN** new candidates are offered
- **AND** the purchase's extraction state is still Reviewed

### Requirement: Deleting a purchase disposes of its receipt under the sharing rule

When a single purchase is deleted, the system SHALL remove its receipt file from the permanent receipt store only if no remaining purchase references it, and only after the purchase's reference to it is gone. Unconfirmed extraction candidates held for the deleted purchase SHALL be discarded.

#### Scenario: An unshared receipt goes with its purchase

- **WHEN** a purchase whose receipt image no other purchase shares is deleted
- **THEN** its file is no longer in the permanent receipt store

#### Scenario: A shared receipt is kept

- **WHEN** two purchases carry receipts with identical bytes and one of them is deleted
- **THEN** the file remains in the permanent receipt store
- **AND** the other purchase's receipt image can still be retrieved

#### Scenario: Candidates go with the deleted purchase

- **WHEN** a purchase with unconfirmed extraction candidates is deleted
- **THEN** no candidates are held for that purchase's identifier

### Requirement: A deleted purchase's invoice is no longer reported as already recorded

After a purchase is deleted, capturing a receipt whose invoice identification code matched that purchase SHALL NOT name it as already recording the invoice.

#### Scenario: Scanning a deleted invoice again

- **WHEN** a purchase carrying the fiscal invoice code "ABC123" is recorded and then deleted
- **AND** a receipt with the invoice code "ABC123" is captured
- **THEN** the capture names no purchase as already recording that invoice

## MODIFIED Requirements

### Requirement: Extraction lifecycle

Every purchase that carries a receipt image or a fiscal identity SHALL have an extraction state, recorded against the purchase, and that state SHALL be observable. A purchase carrying neither SHALL have no extraction state. The states SHALL be Extracted, NeedsReview, Failed and Reviewed. Extraction SHALL run to completion within the request that triggers it — capturing an image or a fiscal QR payload, or re-running extraction for a purchase's receipt — and no Pending or Extracting state SHALL be observable between requests: by the time a capture response or a re-run response is returned, extraction has already reached one of the terminal states Extracted, NeedsReview or Failed. Reviewed SHALL NOT be the outcome of extraction; a purchase reaches it only through a person's review.

#### Scenario: State on capture

- **WHEN** a receipt image or a fiscal QR payload is captured
- **THEN** the response does not return until extraction has completed
- **AND** it reports one of Extracted, NeedsReview or Failed

#### Scenario: Successful extraction

- **WHEN** extraction of a capture completes, its result passes arithmetic validation, and no unverifiable value falls below the confidence threshold
- **THEN** the outcome is Extracted
- **AND** candidate expense lines are available in the response

#### Scenario: Extraction that does not add up

- **WHEN** extraction completes but its result fails arithmetic validation
- **THEN** the outcome is NeedsReview
- **AND** the candidate lines are available with the failing checks reported

#### Scenario: Low confidence on a value arithmetic cannot check

- **WHEN** extraction passes arithmetic validation but reports low confidence for a description, merchant name or category guess
- **THEN** the outcome is NeedsReview
- **AND** the candidate lines are available with those values marked

#### Scenario: Failed extraction

- **WHEN** extraction of an image capture cannot produce any result
- **THEN** the outcome is Failed
- **AND** the reason for failure is available
- **AND** the temporary image remains available so the caller can confirm it with lines entered by hand

#### Scenario: Extraction state is readable

- **WHEN** a purchase with a receipt image or a fiscal identity is retrieved
- **THEN** its extraction state is included, and is one of Extracted, NeedsReview, Failed or Reviewed

#### Scenario: No state without a receipt

- **WHEN** a purchase carrying neither a receipt image nor a fiscal identity is retrieved
- **THEN** it reports no extraction state
