using FlashSaleExplorer.Domain.Common;

namespace FlashSaleExplorer.Domain.FlashSales;

public sealed record PublicationValidationResult(
    bool CanPublish,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    bool UsedUnknownChannelOverride);

public static class PublicationValidator
{
    public const string UnknownChannelWarningCode = "unknown_sale_channel";

    public static PublicationValidationResult ValidateForPublish(
        FlashSale sale,
        bool acknowledgeUnknownChannel = false)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var usedOverride = false;

        if (!sale.RetailerId.HasValue || sale.RetailerId == Guid.Empty)
        {
            errors.Add("RetailerId is required before publishing.");
        }

        if (string.IsNullOrWhiteSpace(sale.Title))
        {
            errors.Add("Title is required before publishing.");
        }

        if (!RetailCategory.IsValid(sale.Category))
        {
            errors.Add($"Category must be one of the approved keys: {string.Join(", ", RetailCategory.All)}.");
        }

        if (!string.IsNullOrWhiteSpace(sale.SourceUrl) && !UrlRules.IsValidHttpOrHttpsUrl(sale.SourceUrl))
        {
            errors.Add("SourceUrl must be a valid HTTP or HTTPS URL.");
        }

        if (sale.StartDateTimeUtc.HasValue && sale.EndDateTimeUtc.HasValue
            && sale.StartDateTimeUtc.Value > sale.EndDateTimeUtc.Value)
        {
            warnings.Add("StartDateTimeUtc is later than EndDateTimeUtc; lifecycle status will be Unknown and flagged for review.");
        }

        if (sale.SaleChannel == SaleChannel.Unknown)
        {
            warnings.Add("SaleChannel is Unknown. Explicit administrator acknowledgement is required to publish.");
            if (!acknowledgeUnknownChannel)
            {
                errors.Add("Publishing with SaleChannel set to Unknown requires explicit administrator acknowledgement.");
            }
            else
            {
                usedOverride = true;
            }
        }

        return new PublicationValidationResult(errors.Count == 0, errors, warnings, usedOverride);
    }
}
