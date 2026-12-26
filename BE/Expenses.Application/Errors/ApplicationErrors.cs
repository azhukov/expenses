namespace Expenses.Application.Errors;

/// <summary>
/// Every stable error code in the system, including the ones raised by a domain rule. Part of the
/// contract for both adapters, so they are not reworded casually.
///
/// The domain contains entities and nothing else, so it declares no codes: an entity signals a
/// violation with the framework exception that fits it, and the use case that called the entity
/// translates that into the code below which names the rule.
/// </summary>
public static class ApplicationErrors
{
    // Raised by a domain rule and translated by the use case that called the entity.
    public const string AmountNegative = "amount.negative";
    public const string AmountPrecision = "amount.precision_exceeded";

    public const string QuantityNegative = "quantity.negative";
    public const string QuantityPrecision = "quantity.precision_exceeded";

    public const string ExpenseDescriptionRequired = "expense.description_required";
    public const string ExpenseDescriptionTooLong = "expense.description_too_long";
    public const string ExpenseUnitRequired = "expense.unit_required";
    public const string ExpenseDiscountIncomplete = "expense.discount_incomplete";
    public const string ExpenseDiscountNegative = "expense.discount_negative";
    public const string ExpenseDiscountPercentageNotAccepted = "expense.discount_percentage_not_accepted";

    public const string PurchaseNoExpenses = "purchase.no_expenses";
    public const string PurchaseReconciliationMismatch = "purchase.reconciliation_mismatch";
    public const string PurchaseOccurrenceRequired = "purchase.occurrence_required";

    public const string CategoryCodeRequired = "category.code_required";
    public const string CategoryNameRequired = "category.name_required";
    public const string CategoryParentCycle = "category.parent_cycle";

    public const string UnitCodeRequired = "unit.code_required";
    public const string UnitNameRequired = "unit.name_required";

    public const string MerchantNameRequired = "merchant.name_required";
    public const string MerchantParentCycle = "merchant.parent_cycle";

    public const string ReceiptStorageKeyInvalid = "receipt_image.storage_key_invalid";
    public const string ReceiptImageContentTypeRequired = "receipt_image.content_type_required";
    public const string ReceiptImageSizeInvalid = "receipt_image.size_invalid";
    public const string ExtractionInvalidTransition = "extraction.invalid_transition";
    public const string ExtractionCandidateDescriptionRequired = "extraction_candidate.description_required";
    public const string ExtractionCandidateAmountRequired = "extraction_candidate.amount_required";

    // Raised above the domain.
    public const string PurchaseNotFound = "purchase.not_found";
    public const string PurchaseClearExpectedCountRequired = "purchase.clear.expected_count_required";
    public const string PurchaseClearExpectedCountInvalid = "purchase.clear.expected_count_invalid";
    public const string PurchaseClearCountMismatch = "purchase.clear.count_mismatch";
    public const string PurchaseOccurrenceConflict = "purchase.occurrence_conflict";
    public const string PurchaseReviewNotAwaiting = "purchase.review.not_awaiting";

    /// <summary>
    /// The receipt is in the family's ledger already, by an invoice code that is exact on both sides.
    /// There is no override (add-families D6).
    /// </summary>
    public const string PurchaseInvoiceAlreadyRecorded = "purchase.invoice_already_recorded";

    /// <summary>
    /// The purchase may be one the family has recorded already. Naming the match as a different one
    /// records it (add-families D7).
    /// </summary>
    public const string PurchasePossibleDuplicate = "purchase.possible_duplicate";

    /// <summary>
    /// Changing a purchase the caller may read but did not record: a family member's (add-families D4).
    /// Anyone else's is <see cref="PurchaseNotFound"/>.
    /// </summary>
    public const string PurchaseNotOwner = "purchase.not_owner";

    public const string CategoryNotFound = "category.not_found";
    public const string CategoryDuplicateCode = "category.duplicate_code";
    public const string CategoryCodeImmutable = "category.code_immutable";
    public const string CategorySystemUndeletable = "category.system_undeletable";
    public const string CategoryHasActiveChildren = "category.has_active_children";
    public const string CategoryInactive = "category.inactive";

    public const string UnitNotFound = "unit.not_found";
    public const string UnitInactive = "unit.inactive";
    public const string UnitCreationNotSupported = "unit.creation_not_supported";

    public const string UnitAliasEmpty = "unit_alias.empty";
    public const string UnitAliasIsUnitCode = "unit_alias.is_unit_code";
    public const string UnitAliasConflict = "unit_alias.conflict";
    public const string UnitAliasNotFound = "unit_alias.not_found";

    public const string MerchantNotFound = "merchant.not_found";
    public const string MerchantSearchTermRequired = "merchant.search_term_required";
    public const string MerchantDuplicateTaxId = "merchant.duplicate_tax_id";
    public const string MerchantHasActiveChildren = "merchant.has_active_children";

    public const string ReceiptImageNotFound = "receipt_image.not_found";
    public const string ReceiptImageUnsupportedFormat = "receipt_image.unsupported_format";
    public const string ReceiptImageTooLarge = "receipt_image.too_large";
    public const string ReceiptFiscalPayloadTooLong = "receipt_image.fiscal_payload_too_long";
    public const string ReceiptFiscalPayloadRequired = "receipt_image.fiscal_payload_required";
    public const string CaptureNotFound = "capture.not_found";
    public const string CaptureIdentityRequired = "capture.identity_required";
    public const string CaptureStateInvalid = "capture.state_invalid";

    public const string ListingPageSizeInvalid = "listing.page_size_invalid";
    public const string ListingRangeInvalid = "listing.range_invalid";

    public const string SearchQueryRequired = "search.query_required";
    public const string SearchLimitInvalid = "search.limit_invalid";
    public const string SearchRangeInvalid = "search.range_invalid";
    public const string SearchTextsRequired = "search.texts_required";

    public const string ExtractionCandidatesNotFound = "extraction.candidates_not_found";
    public const string ExtractionNotAttempted = "extraction.not_attempted";

    // Users and their MCP keys (add-users D11).
    public const string UserNotFound = "user.not_found";
    public const string UserEmailInvalid = "user.email_invalid";
    public const string UserExists = "user.exists";
    public const string UserOwnsPurchases = "user.owns_purchases";
    public const string UserLastAdministrator = "user.last_administrator";

    // Families (add-families D10).
    public const string FamilyNotFound = "family.not_found";
    public const string FamilyNameRequired = "family.name_required";
    public const string FamilyExists = "family.exists";
    public const string FamilyHasMembers = "family.has_members";

    /// <summary>
    /// A signed-in user asking for something only an administrator may do. Distinct from the refusal
    /// of an address that may not use the ledger at all, which the client reports quite differently.
    /// </summary>
    public const string NotAdministrator = "auth.not_administrator";

    /// <summary>An MCP call whose key belongs to nobody, or no longer does since it was regenerated.</summary>
    public const string McpKeyInvalid = "auth.mcp_key_invalid";
}
