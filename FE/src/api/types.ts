/**
 * The API's read shapes, written by hand rather than generated: three endpoints and five shapes do
 * not pay for a codegen step and a build-time dependency on a running API (D14). The cost is that
 * these can drift from the backend silently; revisit once capture and confirm land.
 *
 * Property names are camelCase because that is what ASP.NET Core serialises by default, and enums
 * travel as their names.
 */

/**
 * Where an attached receipt's extraction has got to. `Pending` and `Extracting` no longer exist.
 * `Reviewed` is never an extraction outcome: a person reaches it by checking a purchase.
 */
export type ExtractionState = 'Extracted' | 'NeedsReview' | 'Failed' | 'Reviewed'

/** One expense line. `discountPercentage` is derived by the backend, never stored. */
export interface ExpenseView {
  id: number
  description: string
  quantity: number
  amount: number
  unitId: number | null
  unitPrice: number | null
  categoryId: number | null
  categoryRaw: string | null
  unitRaw: string | null
  listUnitPrice: number | null
  discountAmount: number | null
  discountPercentage: number | null
}

/**
 * A purchase as it is read back. `merchantRaw` travels beside `merchantId` always, because a later
 * match must never erase what was printed — which is why the display name has to be resolved here
 * rather than read off the purchase (D6).
 *
 * `occurredAt` is an offset-less timestamp: wall-clock time, parsed as local (D12).
 */
export interface PurchaseView {
  id: number
  occurredAt: string
  amount: number
  merchantId: number | null
  merchantRaw: string | null
  /** Whether a photograph is stored. A purchase read from its fiscal code alone has none. */
  hasReceiptImage: boolean
  /** The fiscal invoice the purchase was recorded against, apart from its image. */
  fiscal: FiscalInvoiceView | null
  expenses: ExpenseView[]
  totalSaving: number
  savingPercentage: number | null
  /** Null when the purchase carries neither an image nor a fiscal invoice. */
  extractionState: ExtractionState | null
  /** The address of the user who recorded it: the reader, or a member of their family. */
  recordedBy: string
  /** Whether that is the reader, who alone may change it (add-families). */
  isMine: boolean
  /** The address of another member whose purchase carries the same invoice, or null. */
  alsoRecordedBy: string | null
}

/** A merchant in the dictionary the ledger learns. It has no code; its identity is its tax id. */
export interface MerchantView {
  id: number
  name: string
  taxId: string | null
  parentId: number | null
  parentName: string | null
  isActive: boolean
}

/** A category in the seeded and user-extended dictionary. */
export interface CategoryView {
  id: number
  code: string
  name: string
  parentId: number | null
  parentCode: string | null
  isSystem: boolean
  isActive: boolean
}

/**
 * The single error shape every failure of the interface produces. Its `message` is written for a
 * person, so it is what the client shows rather than a vocabulary of its own.
 */
export interface ErrorResponse {
  code: string
  message: string
  fields: Record<string, unknown>
  correlationId: string | null
}

/** Where a fiscal identifier came from. `None` is the absence of any (D20 in the API). */
export type FiscalSource =
  'None' | 'SuppliedAtUpload' | 'DecodedFromCode' | 'ReadAsText' | 'RetrievedFromService'

/** How one arithmetic check came out. */
export type CheckOutcome = 'Passed' | 'Failed' | 'NotApplicable'

/**
 * One arithmetic check, carrying the values that disagreed so the reason survives to the user
 * rather than being reduced to a boolean.
 */
export interface ArithmeticCheck {
  name: string
  outcome: CheckOutcome
  description: string
  values: Record<string, number | null>
}

export interface ArithmeticValidationReport {
  checks: ArithmeticCheck[]
}

/**
 * The fiscal identifiers known from one source. A decoded QR also states the issuer, when the
 * invoice was created and what it came to; the creation timestamp is what lets a purchase be
 * recorded without the user entering a date.
 */
export interface FiscalIdentifiers {
  ikof: string | null
  jikr: string | null
  issuerTaxNumber: string | null
  createdAt: string | null
  total: number | null
}

/**
 * One proposed line. It carries raw numbers the domain would reject — which is why candidates are
 * held apart from a purchase — beside the stage that produced each value and the confidence that
 * stage reported about it.
 */
export interface ExtractionCandidateView {
  lineNumber: number
  /** Null where the line's text could not be read off the photograph. */
  description: string | null
  /** Null where the line's amount could not be read; review supplies it. */
  amount: number | null
  quantity: number | null
  unitPrice: number | null
  listUnitPrice: number | null
  discountAmount: number | null
  taxRatePercent: number | null
  categoryRaw: string | null
  unitRaw: string | null
  categoryId: number | null
  unitId: number | null
  provenance: Record<string, string>
  reportedConfidence: Record<string, number>
  /** True where `unitId` was guessed from the quantity because the printed unit matched nothing. */
  unitInferred: boolean
}

/** What one run of the extraction cascade produced, with the engine that produced it. */
export interface ExtractionResultView {
  engineName: string
  engineVersion: string
  stepsRun: string[]
  candidates: ExtractionCandidateView[]
  total: number | null
  taxRatePercent: number | null
  taxAmount: number | null
  merchantName: string | null
  merchantTaxId: string | null
  provenance: Record<string, string>
  reportedConfidence: Record<string, number>
  /**
   * The date and time printed on the receipt, as read off the image: offset-less wall-clock time.
   * A guess to prefill review with, never a fiscal date. Absent from a server that predates it.
   */
  occurredAt?: string | null
}

/**
 * What capturing an image produced. Nothing here is held server-side: the client carries this
 * forward and resubmits the parts confirmation needs, which is why the review screen keeps it
 * untouched beside the user's edits.
 */
export interface CaptureResult {
  /** Null for a capture of a fiscal QR payload alone, which stored nothing; its payload identifies it. */
  tempKey: string | null
  state: ExtractionState
  failureReason: string | null
  /** Null where extraction failed. */
  result: ExtractionResultView | null
  validation: ArithmeticValidationReport | null
  supplied: FiscalIdentifiers
  extracted: FiscalIdentifiers
  fiscalSource: FiscalSource
  fiscalPayload: string | null
  /**
   * The family's purchase already carrying the invoice this capture established, where one does. A
   * warning for review, unless it says that it prevents confirming.
   */
  alreadyRecorded: AlreadyRecordedInvoice | null
  /**
   * Why the receipt's fiscal code did or did not produce the invoice. Informational only. It never
   * changes `state`. Absent from a server that predates it, which the screen treats like null.
   */
  fiscalDiagnosis?: FiscalDiagnosis | null
}

/** The closed set of reasons the fiscal path did or did not produce an invoice. */
export type FiscalDiagnosisKind =
  | 'NoPayload'
  | 'NotFiscal'
  | 'IncompleteIdentifiers'
  | 'PortalUnreachable'
  | 'PortalRejected'
  | 'NoRecord'
  | 'UnparseableResponse'
  | 'Retrieved'

/** A verification parameter a fiscal code must carry for the service to be asked about it. */
export type FiscalParameter = 'iic' | 'tin' | 'crtd'

/** Why the fiscal path produced, or did not produce, the invoice, with what each kind calls for. */
export interface FiscalDiagnosis {
  kind: FiscalDiagnosisKind
  /** Short and in English. For logs, and as a fallback where no message is written for the kind. */
  detail: string
  /** Set for `IncompleteIdentifiers`. */
  missingParameters: FiscalParameter[] | null
  /** Set for `PortalRejected`. */
  portalStatus: number | null
  /** Set for `UnparseableResponse`: at most 200 characters of what the service answered. */
  responseExcerpt: string | null
  /** The request sent to the fiscal site, wherever one was sent. Absent from older servers. */
  portalRequest?: FiscalPortalRequest | null
}

/** The request the ledger sent to the fiscal site, exactly as it went over the wire. */
export interface FiscalPortalRequest {
  method: string
  url: string
  /** The form fields sent: `iic`, `dateTimeCreated` and `tin`. */
  form: Record<string, string>
}

/** A purchase of the family's that another appears to repeat, as the ledger names it. */
export interface RecordedPurchase {
  purchaseId: number
  /** Offset-less wall-clock time, like every `occurredAt`. */
  occurredAt: string
  amount: number
  /** The address of the user who recorded it. */
  recordedBy: string
  isMine: boolean
}

/** The purchase a capture's invoice appears to be recorded against already. */
export interface AlreadyRecordedInvoice extends RecordedPurchase {
  /** The invoice codes are exact on both sides, so the ledger will refuse to confirm the capture. */
  preventsConfirmation: boolean
}

/**
 * A purchase's fiscal invoice, reported apart from its image. Identifiers are per source; the
 * payload is the verification link, and for a purchase read from its code alone it is the whole
 * receipt.
 */
export interface FiscalInvoiceView {
  ikofSupplied: string | null
  ikofExtracted: string | null
  jikrSupplied: string | null
  jikrExtracted: string | null
  extractedSource: FiscalSource
  payload: string | null
  payloadSource: FiscalSource
  corroboration: 'Absent' | 'Unverified' | 'Corroborated' | 'Disagreed'
}

/** What a unit is measured in. Like a category, it is addressed by code rather than by name. */
export type UnitKind = 'Count' | 'Mass' | 'Volume'

/** A unit in the seeded dictionary. */
export interface UnitView {
  id: number
  code: string
  name: string
  symbol: string
  kind: UnitKind
  isActive: boolean
  /** The spellings a receipt may print for this unit, normalised: lower case, trimmed. */
  aliases: string[]
}

/** A family as an account or a user refers to it (add-families). */
export interface FamilyReference {
  id: number
  name: string
}

/** A family as an administrator sees one. */
export interface FamilyView extends FamilyReference {
  memberCount: number
}

/** The signed-in user's own account: whether they hold an MCP key, never the key (add-users). */
export interface AccountView {
  email: string
  isAdmin: boolean
  hasMcpKey: boolean
  /** The family whose purchases the user shares, or null. */
  family: FamilyReference | null
}

/** A key just generated: the one time the ledger reveals it (add-users D9). */
export interface McpKeyView {
  key: string
}

/** A user as an administrator sees one (add-users). */
export interface UserView {
  id: number
  email: string
  isAdmin: boolean
  hasMcpKey: boolean
  family: FamilyReference | null
}
