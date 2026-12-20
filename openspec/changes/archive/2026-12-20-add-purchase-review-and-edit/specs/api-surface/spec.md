# Spec Delta

## ADDED Requirements

### Requirement: Revising, deleting and reviewing are available over both interfaces

Both interfaces SHALL offer revising a purchase, deleting a purchase, marking a purchase as reviewed, and listing purchases filtered by extraction state, with the same behaviour and the same outcomes. A revision SHALL return the revised purchase. A delete SHALL report success without returning the purchase.

#### Scenario: Revising over HTTP

- **WHEN** a valid revision of an existing purchase is submitted over HTTP
- **THEN** the response reports success and carries the revised purchase

#### Scenario: Revising over MCP

- **WHEN** the update-purchase tool is called with an existing purchase's identifier, an occurrence, an amount and reconciling expense lines
- **THEN** the purchase is revised
- **AND** the tool returns the revised purchase

#### Scenario: A colliding revision names the other purchase

- **WHEN** a revision over either interface collides with the occurrence and amount of another purchase
- **THEN** the error carries a stable code and the identifier of that other purchase

#### Scenario: Deleting over both interfaces

- **WHEN** a purchase is deleted over HTTP or with the delete-purchase tool
- **THEN** the purchase no longer exists
- **AND** deleting it again over either interface reports that it was not found

#### Scenario: Marking reviewed over both interfaces

- **WHEN** a purchase in NeedsReview is marked as reviewed over HTTP or with the mark-purchase-reviewed tool
- **THEN** the purchase is returned in the Reviewed state

#### Scenario: Listing purchases needing review over MCP

- **WHEN** the list-purchases tool is called with the extraction state NeedsReview and no dates
- **THEN** every purchase in NeedsReview is returned, whenever it occurred

## MODIFIED Requirements

### Requirement: HTTP interface for the browser client

The system SHALL expose an HTTP interface covering recording, retrieving, listing, revising and deleting purchases, marking them as reviewed, uploading and retrieving receipt images, working with extraction candidates, searching expenses and categories, and listing and managing reference data including merchants. It SHALL use conventional HTTP status codes and SHALL return errors in a single consistent machine-readable shape carrying a stable error code and a human-readable message.

#### Scenario: Successful creation

- **WHEN** a valid new purchase is submitted over HTTP
- **THEN** the response reports creation and includes the stored purchase with its identifier

#### Scenario: Duplicate submission

- **WHEN** a purchase matching an existing occurrence and amount is submitted over HTTP
- **THEN** the response reports success rather than an error
- **AND** it is distinguishable from the creation of a new purchase
- **AND** it carries the existing purchase

#### Scenario: Validation failure shape

- **WHEN** an invalid request is submitted over HTTP
- **THEN** the response carries a stable error code, a human-readable message, and the offending fields
- **AND** every validation failure across the interface uses that same shape

#### Scenario: Unknown resource

- **WHEN** a purchase that does not exist is requested over HTTP
- **THEN** the response reports that it was not found, in the same error shape

### Requirement: MCP tool surface

The system SHALL expose MCP tools for recording a purchase, retrieving a purchase, listing purchases over a date range or by extraction state, revising a purchase, deleting a purchase, marking a purchase as reviewed, searching expenses and categories, listing and searching reference data including merchants, confirming a capture into a purchase, and reading and re-running extraction. Each tool SHALL declare a schema for its arguments, and SHALL describe in its own description what it does and when to use it. Reference data SHALL be addressed by code in tool arguments, never by display name.

#### Scenario: Tools are discoverable

- **WHEN** a client lists the available tools
- **THEN** each tool is returned with its argument schema and a description of its purpose

#### Scenario: Recording a purchase over MCP

- **WHEN** the record-purchase tool is called with a valid occurrence, amount and expense lines
- **THEN** the purchase is stored
- **AND** the tool returns the stored purchase including its identifier

#### Scenario: Confirming a capture over MCP

- **WHEN** the confirm-capture tool is called with a temporary key, an amount and expense lines that reconcile
- **THEN** a purchase is created with its receipt already attached

#### Scenario: Reference data addressed by code

- **WHEN** a tool argument names a category by the code GROCERIES
- **THEN** the category is resolved
- **AND** a display name is not accepted in place of a code

#### Scenario: The delete tool says it cannot be undone

- **WHEN** a client lists the available tools
- **THEN** the delete-purchase tool's description states that deletion is permanent
