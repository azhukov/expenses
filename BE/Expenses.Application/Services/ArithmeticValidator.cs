using Expenses.Application.Dtos;

namespace Expenses.Application.Services;

/// <summary>
/// The arithmetic oracle (D20). A pure function over an extraction result: it decides whether the
/// numbers were read correctly, replacing a confidence score a model reports about itself. It reads
/// nothing but the result and alters nothing at all. It lives here rather than in the domain
/// because it is not an entity, and the domain holds nothing else.
/// </summary>
public static class ArithmeticValidator
{
    /// <summary>Money is compared at the precision a receipt prints it.</summary>
    private const int ComparisonScale = 2;

    /// <summary>The most rounding one line can move the tax a till prints for it.</summary>
    private const decimal HalfCent = 0.005m;

    /// <summary>
    /// The most a weighed line's list price, discount and amount can disagree once each is brought to
    /// cents on its own: three roundings of half a cent each.
    /// </summary>
    private const decimal OneCent = 0.01m;

    public static ArithmeticValidationReport Validate(ExtractionArithmetic result)
        => new([
            CheckLineSum(result),
            CheckLineDiscounts(result),
            CheckTotalTax(result),
        ]);

    private static ArithmeticCheck CheckLineSum(ExtractionArithmetic result)
    {
        if (result.Total is not { } total || result.Lines.Count == 0)
        {
            return ArithmeticCheck.NotApplicable(
                ArithmeticChecks.LineSum,
                "No total, or no lines, to sum against.");
        }

        // A line nobody could read an amount for cannot be summed, and a sum that silently left it
        // out would agree with nothing. It fails, which is what sends the receipt to review.
        var unread = result.Lines.Where(line => line.Amount is null).ToList();

        if (unread.Count > 0)
        {
            return new ArithmeticCheck(
                ArithmeticChecks.LineSum,
                CheckOutcome.Failed,
                $"{unread.Count} of {result.Lines.Count} lines have no amount, so the lines cannot be summed against the extracted total {total}.",
                new Dictionary<string, decimal?>
                {
                    ["total"] = total,
                    ["linesWithoutAmount"] = unread.Count,
                });
        }

        decimal sum = result.Lines.Sum(line => line.Amount!.Value);
        bool agrees = Round(sum) == Round(total);

        return new ArithmeticCheck(
            ArithmeticChecks.LineSum,
            agrees ? CheckOutcome.Passed : CheckOutcome.Failed,
            agrees
                ? $"The lines sum to the extracted total {total}."
                : $"The extracted total is {total} while the lines sum to {sum}.",
            new Dictionary<string, decimal?>
            {
                ["total"] = total,
                ["computedSum"] = sum,
            });
    }

    private static ArithmeticCheck CheckLineDiscounts(ExtractionArithmetic result)
    {
        var checkable = result.Lines
            .Where(line => line.ListPrice.HasValue && line.Discount.HasValue && line.Amount.HasValue)
            .ToList();

        if (checkable.Count == 0)
        {
            return ArithmeticCheck.NotApplicable(
                ArithmeticChecks.LineDiscount,
                "No line carries both a list price and a discount.");
        }

        foreach (var line in checkable)
        {
            decimal computed = line.ListPrice!.Value - line.Discount!.Value;

            // A till prints a weighed line to four places (0.626 kg x 4.99 lists 3.1237, less 20.0401%
            // pays 2.4977), and the list price, the discount and the amount are each brought to cents
            // separately: 3.12 less 0.63 is 2.49 against 2.50 paid, from a reading that was exact. A
            // line sold in whole units prints its money in cents and is still checked to the cent.
            decimal tolerance = line.Quantity is { } quantity && quantity != decimal.Truncate(quantity)
                ? OneCent
                : 0m;

            if (Math.Abs(Round(computed) - Round(line.Amount!.Value)) <= tolerance)
            {
                continue;
            }

            return new ArithmeticCheck(
                ArithmeticChecks.LineDiscount,
                CheckOutcome.Failed,
                $"Line {line.LineNumber} lists {line.ListPrice} less {line.Discount}, "
                + $"which is {computed}, but its amount is {line.Amount}.",
                new Dictionary<string, decimal?>
                {
                    ["lineNumber"] = line.LineNumber,
                    ["listPrice"] = line.ListPrice,
                    ["discount"] = line.Discount,
                    ["computedAmount"] = computed,
                    ["amount"] = line.Amount,
                });
        }

        return new ArithmeticCheck(
            ArithmeticChecks.LineDiscount,
            CheckOutcome.Passed,
            $"List price less discount equals the line amount on all {checkable.Count} discounted lines.",
            new Dictionary<string, decimal?> { ["checkedLines"] = checkable.Count });
    }

    private static ArithmeticCheck CheckTotalTax(ExtractionArithmetic result)
    {
        if (result.Total is not { } total
            || result.TaxRatePercent is not { } ratePercent
            || result.TaxAmount is not { } taxAmount)
        {
            return ArithmeticCheck.NotApplicable(
                ArithmeticChecks.TotalTax,
                "No total, tax rate and tax amount to check against one another.");
        }

        // Tills do not all tax the printed total. Some round VAT line by line and sum it (a
        // restaurant's 4.84, 2.10 and 5.16 at 15% print 1.57, where 12.10 implies 1.58); some tax
        // the lines before rounding them (IDEA's 9.5946 prints 1.67, where 9.59 implies 1.66). Each
        // line's rounding moves the tax by at most half a cent, so that is the slack allowed per
        // line, and no more: a single-line receipt is still checked to the cent.
        decimal rate = ratePercent / 100m;
        decimal exact = total / (1m + rate) * rate;
        decimal computed = Round(exact);
        decimal tolerance = HalfCent * Math.Max(1, result.Lines.Count);
        bool agrees = computed == Round(taxAmount) || Math.Abs(exact - taxAmount) <= tolerance;

        return new ArithmeticCheck(
            ArithmeticChecks.TotalTax,
            agrees ? CheckOutcome.Passed : CheckOutcome.Failed,
            agrees
                ? $"A total of {total} at {ratePercent}% implies the extracted tax {taxAmount}."
                : $"A total of {total} at {ratePercent}% implies tax of {computed}, but {taxAmount} was extracted.",
            new Dictionary<string, decimal?>
            {
                ["total"] = total,
                ["taxRatePercent"] = ratePercent,
                ["taxAmount"] = taxAmount,
                ["computedTaxAmount"] = computed,
            });
    }

    private static decimal Round(decimal value)
        => Math.Round(value, ComparisonScale, MidpointRounding.AwayFromZero);
}
