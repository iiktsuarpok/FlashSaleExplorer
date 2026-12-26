using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.FlashSales;
using FlashSaleExplorer.Domain.Provenance;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FlashSaleExplorer.Infrastructure.Ingestion;

public sealed class FileIngestionProcessor(
    AppDbContext db,
    IClock clock,
    IConfiguration configuration)
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;

    public async Task<(IngestionRecord? Record, string? Error)> ProcessAsync(
        string fileName,
        string contentType,
        Stream content,
        string correlationId,
        CancellationToken cancellationToken = default,
        IngestionSourceType sourceType = IngestionSourceType.FileImport,
        string? originalReference = null)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!IsSupported(extension, contentType))
        {
            return (null, "Unsupported file type. Use .txt, .html, .csv, or .json with a matching MIME type.");
        }

        if (content.CanSeek && content.Length > MaxFileSizeBytes)
        {
            return (null, "The uploaded file exceeds the 5 MB limit.");
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > MaxFileSizeBytes)
        {
            return (null, "The uploaded file exceeds the 5 MB limit.");
        }

        var now = clock.UtcNow;
        var bytes = buffer.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var root = ResolveRawRoot();
        Directory.CreateDirectory(root);

        var relativeKey = $@"{now:yyyy}\{now:MM}\{hash}{extension}";
        var fullPath = Path.GetFullPath(Path.Combine(root, relativeKey));
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Unsafe raw storage path.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);

        var retentionDays = Math.Clamp(configuration.GetValue<int?>("Storage:RetentionDays") ?? 90, 1, 3650);
        var record = new IngestionRecord
        {
            SourceType = sourceType,
            OriginalReference = originalReference ?? fileName,
            CollectedAtUtc = now,
            ContentType = contentType,
            RawStorageKey = relativeKey,
            ContentHash = hash,
            ProcessingStatus = IngestionProcessingStatus.Pending,
            RetainUntilUtc = now.AddDays(retentionDays),
            CorrelationId = correlationId
        };
        db.IngestionRecords.Add(record);

        var job = new ProcessingJob
        {
            IngestionRecordId = record.Id,
            Status = ProcessingJobStatus.Running,
            StartedAtUtc = now,
            CorrelationId = correlationId
        };
        db.ProcessingJobs.Add(job);

        try
        {
            var text = Encoding.UTF8.GetString(bytes);
            var candidates = await ExtractCandidatesAsync(extension, text, record.Id, now, cancellationToken);
            if (sourceType == IngestionSourceType.UrlSubmission && originalReference is not null)
            {
                var previousHash = await db.IngestionRecords
                    .Where(existing => existing.SourceType == IngestionSourceType.UrlSubmission
                        && existing.OriginalReference == originalReference)
                    .OrderByDescending(existing => existing.CollectedAtUtc)
                    .Select(existing => existing.ContentHash)
                    .FirstOrDefaultAsync(cancellationToken);
                if (previousHash is not null && !string.Equals(previousHash, hash, StringComparison.Ordinal))
                {
                    foreach (var candidate in candidates)
                    {
                        var warnings = JsonSerializer.Deserialize<List<string>>(candidate.ValidationWarningsJson) ?? [];
                        warnings.Add("Source content changed since the previous URL submission.");
                        candidate.ValidationWarningsJson = JsonSerializer.Serialize(warnings);
                    }
                }
            }
            db.ExtractionResults.AddRange(candidates);
            record.ProcessingStatus = IngestionProcessingStatus.Processed;
            job.Status = ProcessingJobStatus.Completed;
            job.CompletedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return (record, null);
        }
        catch (Exception ex)
        {
            record.ProcessingStatus = IngestionProcessingStatus.Failed;
            record.ErrorMessage = ex.Message;
            job.Status = ProcessingJobStatus.Failed;
            job.ErrorSummary = ex.Message;
            job.CompletedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return (record, ex.Message);
        }
    }

    private async Task<IReadOnlyList<ExtractionResult>> ExtractCandidatesAsync(
        string extension,
        string text,
        Guid ingestionRecordId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Dictionary<string, string?>> structured = extension switch
        {
            ".csv" => ParseCsv(text),
            ".json" => ParseJson(text),
            ".html" => [ParseHtml(text)],
            _ => [ParseText(text)]
        };

        var retailers = await db.Retailers.ToListAsync(cancellationToken);
        var existingSales = await db.FlashSales
            .Include(s => s.Retailer)
            .ToListAsync(cancellationToken);

        var results = new List<ExtractionResult>();
        foreach (var fields in structured)
        {
            var title = First(fields, "title", "name", "promotion", "event", "sale");
            var description = First(fields, "description", "details", "summary", "text");
            var rawRetailer = First(fields, "retailer", "merchant", "brand", "store");
            var sourceUrl = First(fields, "url", "source_url", "sourceurl", "link");
            var discount = First(fields, "discount", "offer", "promotion");
            var categoryText = First(fields, "category", "department");

            if (string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(description))
            {
                title = description.Length <= 300 ? description : description[..300];
            }
            title = title?.Trim();
            if (string.IsNullOrWhiteSpace(title))
            {
                title = "Imported promotion";
            }

            var matchedRetailer = FindRetailer(rawRetailer, retailers);
            var category = RetailCategory.NormalizeOrOther(categoryText);
            var language = DetectLanguage(title + " " + description);
            var channel = DetectChannel(title + " " + description);
            var body = (title + " " + description).ToLowerInvariant();
            var classification = Classify(body);

            var warnings = new List<string>();
            if (matchedRetailer is null && !string.IsNullOrWhiteSpace(rawRetailer))
            {
                warnings.Add("Retailer could not be matched automatically.");
            }
            if (string.IsNullOrWhiteSpace(sourceUrl))
            {
                warnings.Add("Source URL is missing.");
            }
            if (classification is ClassificationCategory.Uncertain)
            {
                warnings.Add("Classification needs manual confirmation.");
            }

            var duplicateMatches = FindDuplicates(title, sourceUrl, matchedRetailer?.Id, existingSales);
            var confidence = classification == ClassificationCategory.FlashSale ? 0.75 : 0.45;
            if (matchedRetailer is not null) confidence += 0.1;
            if (!string.IsNullOrWhiteSpace(sourceUrl)) confidence += 0.05;
            confidence = Math.Min(confidence, 1);

            var evidence = new List<string>();
            if (!string.IsNullOrWhiteSpace(description)) evidence.Add(description[..Math.Min(description.Length, 500)]);

            results.Add(new ExtractionResult
            {
                IngestionRecordId = ingestionRecordId,
                ClassificationCategory = classification,
                RetailerRawText = rawRetailer,
                MatchedRetailerId = matchedRetailer?.Id,
                Title = title,
                Description = description,
                SourceLanguage = language,
                TimeZone = "America/Toronto",
                DiscountDescription = discount,
                Currency = First(fields, "currency") ?? (classification == ClassificationCategory.FlashSale ? "CAD" : null),
                Category = category,
                SaleChannel = channel,
                GeographicScopeJson = JsonSerializer.Serialize(new
                {
                    scopeType = "Unknown",
                    countryCode = "CA",
                    provinceCode = "QC",
                    cityNames = Array.Empty<string>(),
                    rawText = (string?)null
                }),
                SourceUrl = NormalizeSourceUrl(sourceUrl),
                Confidence = confidence,
                EvidenceJson = JsonSerializer.Serialize(evidence),
                ExtractedFieldsJson = JsonSerializer.Serialize(fields),
                ValidationWarningsJson = JsonSerializer.Serialize(warnings),
                DuplicateMatchesJson = JsonSerializer.Serialize(duplicateMatches),
                ReviewStatus = ExtractionReviewStatus.Pending,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
        }

        return results;
    }

    public static bool IsSupported(string extension, string contentType)
    {
        var ct = contentType.ToLowerInvariant().Split(';')[0].Trim();
        return extension switch
        {
            ".txt" => ct is "text/plain" or "application/octet-stream",
            ".html" => ct is "text/html" or "application/xhtml+xml" or "application/octet-stream",
            ".csv" => ct is "text/csv" or "application/csv" or "text/plain" or "application/octet-stream",
            ".json" => ct is "application/json" or "text/json" or "application/octet-stream",
            _ => false
        };
    }

    private string ResolveRawRoot()
    {
        var configured = configuration["Storage:RawIngestionPath"] ?? "./data/raw-ingestion";
        var contentRoot = configuration["ContentRootPath"];
        var root = Path.IsPathFullyQualified(configured)
            ? configured
            : Path.Combine(string.IsNullOrWhiteSpace(contentRoot) ? Directory.GetCurrentDirectory() : contentRoot, configured);
        return Path.GetFullPath(root);
    }

    private static IReadOnlyList<Dictionary<string, string?>> ParseJson(string text)
    {
        using var doc = JsonDocument.Parse(text);
        var rows = new List<Dictionary<string, string?>>();
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                rows.Add(FlattenObject(item));
            }
        }
        else
        {
            rows.Add(FlattenObject(doc.RootElement));
        }
        return rows;
    }

    private static Dictionary<string, string?> FlattenObject(JsonElement element)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (element.ValueKind != JsonValueKind.Object) return result;
        foreach (var property in element.EnumerateObject())
        {
            var value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => property.Value.ToString()
            };
            result[property.Name] = value;
        }
        return result;
    }

    private static IReadOnlyList<Dictionary<string, string?>> ParseCsv(string text)
    {
        using var reader = new StringReader(text);
        var headerLine = reader.ReadLine();
        if (headerLine is null) return [];
        var headers = ParseCsvLine(headerLine);
        var rows = new List<Dictionary<string, string?>>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var values = ParseCsvLine(line);
            var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Count; i++)
            {
                row[headers[i].Trim()] = i < values.Count ? values[i].Trim() : null;
            }
            rows.Add(row);
        }
        return rows;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted)
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        values.Add(current.ToString());
        return values;
    }

    private static Dictionary<string, string?> ParseHtml(string text)
    {
        var sanitized = SanitizeHtml(text);
        var title = Regex.Match(sanitized, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var ogTitle = ReadMetaContent(sanitized, "og:title", "twitter:title");
        var description = ReadMetaContent(sanitized, "og:description", "description");
        var body = Regex.Replace(sanitized, @"<[^>]+>", " ");
        body = Regex.Replace(body, @"\s+", " ").Trim();
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = WebUtility.HtmlDecode(ogTitle ?? (title.Success ? title.Groups[1].Value : null)),
            ["description"] = WebUtility.HtmlDecode(description ?? (body.Length > 8000 ? body[..8000] : body)),
            ["url"] = ReadMetaContent(sanitized, "og:url")
        };
        return result;
    }

    private static string SanitizeHtml(string html)
    {
        var sanitized = Regex.Replace(html, @"<!--.*?-->", " ", RegexOptions.Singleline);
        foreach (var tag in new[] { "script", "style", "iframe", "object", "embed", "svg", "math", "template", "noscript", "form" })
        {
            sanitized = Regex.Replace(
                sanitized,
                $@"<{tag}\b[^>]*>.*?(?:</{tag}\s*>|$)",
                " ",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
        }
        sanitized = Regex.Replace(
            sanitized,
            @"<(script|style|iframe|object|embed|svg|math|template|noscript|form)\b[^>]*/>",
            " ",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        sanitized = Regex.Replace(sanitized, @"\s+on[a-z]+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", "", RegexOptions.IgnoreCase);
        sanitized = Regex.Replace(
            sanitized,
            @"\s+(href|src|action|formaction)\s*=\s*(""|')\s*(javascript|data):.*?\2",
            "",
            RegexOptions.IgnoreCase);
        return sanitized;
    }

    private static string? ReadMetaContent(string html, params string[] names)
    {
        foreach (Match tag in Regex.Matches(html, @"<meta\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var name = Regex.Match(tag.Value, @"(?:name|property)\s*=\s*(""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
            if (!name.Success) continue;
            var actualName = name.Groups[2].Success ? name.Groups[2].Value
                : name.Groups[3].Success ? name.Groups[3].Value : name.Groups[4].Value;
            if (!names.Contains(actualName, StringComparer.OrdinalIgnoreCase)) continue;

            var content = Regex.Match(tag.Value, @"content\s*=\s*(""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
            if (!content.Success) continue;
            return content.Groups[2].Success ? content.Groups[2].Value
                : content.Groups[3].Success ? content.Groups[3].Value : content.Groups[4].Value;
        }
        return null;
    }

    private static Dictionary<string, string?> ParseText(string text)
    {
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = lines.FirstOrDefault()?.Trim(),
            ["description"] = string.Join(" ", lines.Skip(1)).Trim()
        };
    }

    private static string? First(IReadOnlyDictionary<string, string?> fields, params string[] names)
    {
        foreach (var name in names)
        {
            if (fields.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }
        return null;
    }

    public static ClassificationCategory Classify(string text)
    {
        var lower = text.ToLowerInvariant();
        var flashTerms = new[] { "flash sale", "soldes", "ventes flash", "limited time", "durée limitée", "sale ends", "se termine", "promo" };
        var productTerms = new[] { "product discount", "off", "discounted", "$", "%", "réduit", "rabais" };
        var irrelevant = new[] { "privacy policy", "newsletter", "sign up", "subscribe", "politique de confidentialité", "inscription" };
        if (irrelevant.Any(lower.Contains)) return ClassificationCategory.GeneralPromotion;
        if (flashTerms.Any(lower.Contains)) return ClassificationCategory.FlashSale;
        if (productTerms.Any(lower.Contains) && !flashTerms.Any(lower.Contains)) return ClassificationCategory.ProductDiscount;
        return ClassificationCategory.Uncertain;
    }

    private static SourceLanguage DetectLanguage(string text)
    {
        var lower = text.ToLowerInvariant();
        var fr = new[] { "vente", "soldes", "réduit", "détail", "aujourd'hui", "jusqu'au", "en ligne" };
        var en = new[] { "sale", "discount", "today", "until", "online", "flash" };
        var frCount = fr.Count(lower.Contains);
        var enCount = en.Count(lower.Contains);
        if (frCount == 0 && enCount == 0) return SourceLanguage.Unknown;
        return frCount > enCount ? SourceLanguage.Fr : SourceLanguage.En;
    }

    private static SaleChannel DetectChannel(string text)
    {
        var lower = text.ToLowerInvariant();
        var online = lower.Contains("online") || lower.Contains("en ligne") || lower.Contains("web");
        var physical = lower.Contains("in-store") || lower.Contains("store") || lower.Contains("en magasin") || lower.Contains("magasin");
        if (online && physical) return SaleChannel.Both;
        if (online) return SaleChannel.Online;
        if (physical) return SaleChannel.Physical;
        return SaleChannel.Unknown;
    }

    private static Domain.Retailers.Retailer? FindRetailer(
        string? rawRetailer,
        IEnumerable<Domain.Retailers.Retailer> retailers)
    {
        if (string.IsNullOrWhiteSpace(rawRetailer)) return null;
        var term = Normalize(rawRetailer);
        return retailers.FirstOrDefault(r =>
            Normalize(r.Name) == term || Normalize(r.NormalizedName) == term);
    }

    private static string Normalize(string value) =>
        Regex.Replace(value.ToLowerInvariant().Trim(), @"[^a-z0-9]+", "");

    private static string? NormalizeSourceUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(uri.UserInfo)
            || SafeUrlFetcher.HasSensitiveQueryParameter(uri))
            return null;
        return uri.AbsoluteUri;
    }

    private static IReadOnlyList<object> FindDuplicates(
        string title,
        string? sourceUrl,
        Guid? retailerId,
        IEnumerable<FlashSale> sales)
    {
        var normalizedTitle = Normalize(title);
        var canonicalUrl = NormalizeSourceUrl(sourceUrl);
        var matches = sales
            .Where(s =>
                (retailerId.HasValue && s.RetailerId == retailerId)
                || Normalize(s.Title) == normalizedTitle
                || (!string.IsNullOrWhiteSpace(canonicalUrl)
                    && !string.IsNullOrWhiteSpace(s.SourceUrl)
                    && Uri.TryCreate(s.SourceUrl, UriKind.Absolute, out var u)
                    && u.AbsoluteUri == canonicalUrl))
            .Take(10)
            .Select(s => new { flashSaleId = s.Id, title = s.Title, publicationStatus = s.PublicationStatus.ToString() })
            .Cast<object>()
            .ToList();
        return matches;
    }
}
