# Spec Delta

## MODIFIED Requirements

### Requirement: HTTP interface for the browser client

The system SHALL expose an HTTP interface covering recording, retrieving and listing purchases, uploading and retrieving receipt images, working with extraction candidates, searching expenses and categories, and listing and managing reference data including merchants. It SHALL use conventional HTTP status codes and SHALL return errors in a single consistent machine-readable shape carrying a stable error code and a human-readable message.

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

The system SHALL expose MCP tools for recording a purchase, retrieving a purchase, listing purchases over a date range, searching expenses and categories, listing and searching reference data including merchants, confirming a capture into a purchase, and reading and re-running extraction. Each tool SHALL declare a schema for its arguments, and SHALL describe in its own description what it does and when to use it. Reference data SHALL be addressed by code in tool arguments, never by display name.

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

## ADDED Requirements

### Requirement: Searches are available over both interfaces

Both interfaces SHALL search expenses into groups, return the lines behind given description texts, and search categories, with the same results and the same validation outcomes for the same inputs. Search tool descriptions SHALL tell an assistant that relevance scores only compare results within one answer, and that it is to judge which results answer a question.

#### Scenario: Searching expenses over MCP

- **WHEN** the search-expenses tool is called with the query "coffee" and an October date range
- **THEN** it returns ranked groups, each with its description, score, line count, total, category codes and dates

#### Scenario: Searching expenses over HTTP

- **WHEN** an expense search for "coffee" with an October date range is requested over HTTP
- **THEN** the response carries the same groups, in the same order, as the MCP tool returns for the same inputs

#### Scenario: Retrieving lines over both interfaces

- **WHEN** the lines for "KAFA BARCAFFE 200G" are requested over either interface
- **THEN** both return the same lines

#### Scenario: Searching categories over both interfaces

- **WHEN** categories are searched for "jogurt" over either interface
- **THEN** both return the same categories in the same order

#### Scenario: A rejected search is rejected the same way

- **WHEN** an expense search with an empty query is made over either interface
- **THEN** both reject it with the same stable error code

#### Scenario: Tool descriptions guide the judgement

- **WHEN** a client lists the available tools
- **THEN** the search-expenses tool's description says that scores compare results only within one answer
