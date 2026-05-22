using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeminiCliChatTester;

public sealed class JiraService
{
    private readonly HttpClient _httpClient = new();
    private string _lastSearchJql = string.Empty;
    private int _lastSearchResultCount;
    private IReadOnlyDictionary<string, string>? _fieldNamesById;

    public string LastSearchJql => _lastSearchJql;
    public int LastSearchResultCount => _lastSearchResultCount;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl)
        && !string.IsNullOrWhiteSpace(Email)
        && !string.IsNullOrWhiteSpace(ApiToken);

    private static string BaseUrl => GetSetting("JIRA_BASE_URL").TrimEnd('/');
    private static string Email => GetSetting("JIRA_EMAIL");
    private static string ApiToken => GetSetting("JIRA_API_TOKEN");

    public async Task<IReadOnlyList<JiraWorkItem>> SearchStoriesAsync(JiraStoryFilter filter)
    {
        EnsureConfigured();
        ConfigureAuthHeader();

        _lastSearchJql = BuildJql(filter);
        _lastSearchResultCount = 0;

        var payload = new
        {
            jql = _lastSearchJql,
            maxResults = Math.Clamp(filter.MaxResults, 1, 200),
            fields = new[]
            {
                "summary",
                "status",
                "assignee",
                "fixVersions",
                "customfield_10020",
                "customfield_10016"
            }
        };

        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync($"{BaseUrl}/rest/api/3/search/jql", content);
        var responseJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Jira search failed ({response.StatusCode}) using /rest/api/3/search/jql: {responseJson}");
        }

        using var document = JsonDocument.Parse(responseJson);
        var issues = document.RootElement.GetProperty("issues");
        var results = new List<JiraWorkItem>();

        foreach (var issue in issues.EnumerateArray())
        {
            var fields = issue.GetProperty("fields");
            results.Add(new JiraWorkItem
            {
                Key = issue.GetProperty("key").GetString() ?? string.Empty,
                Summary = GetString(fields, "summary"),
                Status = GetNestedString(fields, "status", "name"),
                Assignee = GetNestedString(fields, "assignee", "displayName"),
                FixVersions = GetFixVersions(fields),
                Sprint = GetSprint(fields),
                StoryPoints = GetStoryPoints(fields)
            });
        }

        _lastSearchResultCount = results.Count;
        return results;
    }

    public async Task<string> GetStoryHtmlAsync(string issueKey)
    {
        EnsureConfigured();
        ConfigureAuthHeader();

        const string fieldsParameter = "*all";
        using var response = await _httpClient.GetAsync($"{BaseUrl}/rest/api/3/issue/{Uri.EscapeDataString(issueKey)}?expand=renderedFields&fields={fieldsParameter}");
        var responseJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Jira issue HTML load failed ({response.StatusCode}): {responseJson}");
        }

        using var document = JsonDocument.Parse(responseJson);
        var root = document.RootElement;
        var fields = root.GetProperty("fields");
        var key = root.GetProperty("key").GetString() ?? issueKey;
        var summary = GetString(fields, "summary");
        var status = GetNestedString(fields, "status", "name");
        var assignee = GetNestedString(fields, "assignee", "displayName");
        var sprint = GetSprint(fields);
        var fixVersions = GetFixVersions(fields);

        var attachmentPreviews = await BuildAttachmentPreviewsAsync(fields);
        var renderedDescription = PrepareRenderedStoryContent(GetRenderedDescription(root, fields), attachmentPreviews);
        var acceptanceCriteriaHtml = PrepareRenderedStoryContent(await GetRenderedAcceptanceCriteriaAsync(root, fields), attachmentPreviews);
        var acceptanceCriteriaSection = BuildOptionalHtmlSection("Acceptance Criteria", acceptanceCriteriaHtml);
        var attachmentsHtml = BuildAttachmentsHtml(attachmentPreviews);

        return $$"""
<!doctype html>
<html>
<head>
<meta charset="utf-8">
<style>
body { font-family: Segoe UI, Arial, sans-serif; margin: 0; color: #1f2933; background: #f5f7fb; }
.page { padding: 22px; }
.card { background: #fff; border: 1px solid #d9e2ec; border-radius: 10px; padding: 18px 20px; box-shadow: 0 8px 20px rgba(15,23,42,.08); }
h1 { font-size: 20px; margin: 0 0 8px; color: #102a43; }
.meta { display: flex; gap: 8px; flex-wrap: wrap; margin: 12px 0 18px; }
.pill { background: #e6f0ff; color: #174ea6; border-radius: 999px; padding: 5px 10px; font-size: 12px; font-weight: 600; }
.section-title { margin-top: 20px; font-size: 14px; text-transform: uppercase; letter-spacing: .06em; color: #52606d; }
.description { line-height: 1.5; font-size: 14px; }
.inline-attachment { margin: 14px 0 20px; border: 1px solid #d9e2ec; border-radius: 8px; padding: 10px; background: #fbfdff; }
.inline-attachment-image { max-width: 100%; max-height: 520px; border-radius: 6px; display: block; object-fit: contain; }
.caption { margin-top: 7px; color: #52606d; font-size: 12px; }
.attachments { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 14px; margin-top: 10px; }
.attachment { border: 1px solid #d9e2ec; border-radius: 8px; padding: 10px; background: #fbfdff; overflow: hidden; }
.attachment img { max-width: 100%; max-height: 360px; border-radius: 6px; display: block; margin-bottom: 8px; object-fit: contain; }
a { color: #0967d2; }
pre { white-space: pre-wrap; font-family: Consolas, monospace; }
</style>
</head>
<body>
<div class="page">
  <div class="card">
    <h1>{{WebUtility.HtmlEncode(key)}} - {{WebUtility.HtmlEncode(summary)}}</h1>
    <div class="meta">
      <span class="pill">Status: {{WebUtility.HtmlEncode(status)}}</span>
      <span class="pill">Assignee: {{WebUtility.HtmlEncode(assignee)}}</span>
      <span class="pill">Sprint: {{WebUtility.HtmlEncode(sprint)}}</span>
      <span class="pill">Fix: {{WebUtility.HtmlEncode(fixVersions)}}</span>
    </div>
    <div class="section-title">Description</div>
    <div class="description">{{renderedDescription}}</div>
    {{acceptanceCriteriaSection}}
    {{attachmentsHtml}}
  </div>
</div>
</body>
</html>
""";
    }

    private static string BuildJql(JiraStoryFilter filter)
    {
        var clauses = new List<string>();

        if (!string.IsNullOrWhiteSpace(filter.SpaceOrProject))
        {
            clauses.Add($"project = {FormatProjectValue(filter.SpaceOrProject)}");
        }

        if (!string.IsNullOrWhiteSpace(filter.IssueType))
        {
            clauses.Add($"issuetype = {Quote(filter.IssueType)}");
        }

        if (!string.IsNullOrWhiteSpace(filter.LeadConsultant))
        {
            clauses.Add(filter.LeadConsultant.Equals("Current User", StringComparison.OrdinalIgnoreCase)
                ? "\"Lead Consultant\" = currentUser()"
                : $"\"Lead Consultant\" = {Quote(filter.LeadConsultant)}");
        }

        if (!string.IsNullOrWhiteSpace(filter.Sprint))
        {
            clauses.Add($"Sprint = {Quote(filter.Sprint)}");
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            clauses.Add($"status = {Quote(filter.Status)}");
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            clauses.Add($"text ~ {Quote(filter.SearchText)}");
        }

        return string.Join(" AND ", clauses) + " ORDER BY updated DESC";
    }

    private static string FormatProjectValue(string spaceOrProject)
    {
        var configuredProjectKey = GetSetting("JIRA_PROJECT_KEY");
        var projectValue = !string.IsNullOrWhiteSpace(configuredProjectKey)
            ? configuredProjectKey
            : spaceOrProject;

        return LooksLikeProjectKey(projectValue)
            ? projectValue
            : Quote(projectValue);
    }

    private static bool LooksLikeProjectKey(string value)
    {
        return Regex.IsMatch(value.Trim(), "^[A-Z][A-Z0-9_]+$");
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException(BuildConfigurationErrorMessage());
        }
    }

    private void ConfigureAuthHeader()
    {
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{ApiToken}"));
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        _httpClient.DefaultRequestHeaders.Accept.Clear();
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    private async Task<IReadOnlyDictionary<string, string>> GetFieldNamesByIdAsync()
    {
        if (_fieldNamesById is not null)
        {
            return _fieldNamesById;
        }

        using var response = await _httpClient.GetAsync($"{BaseUrl}/rest/api/3/field");
        var responseJson = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            _fieldNamesById = new Dictionary<string, string>();
            return _fieldNamesById;
        }

        using var document = JsonDocument.Parse(responseJson);
        _fieldNamesById = document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.EnumerateArray()
                .Select(field => new
                {
                    Id = GetString(field, "id"),
                    Name = GetString(field, "name")
                })
                .Where(field => !string.IsNullOrWhiteSpace(field.Id) && !string.IsNullOrWhiteSpace(field.Name))
                .GroupBy(field => field.Id)
                .ToDictionary(group => group.Key, group => group.First().Name)
            : new Dictionary<string, string>();

        return _fieldNamesById;
    }

    private static string BuildConfigurationErrorMessage()
    {
        return "Jira is not configured. "
               + $"JIRA_BASE_URL: {DescribeSetting("JIRA_BASE_URL")}; "
               + $"JIRA_EMAIL: {DescribeSetting("JIRA_EMAIL")}; "
               + $"JIRA_API_TOKEN: {DescribeSetting("JIRA_API_TOKEN", maskValue: true)}.";
    }

    private static string DescribeSetting(string name, bool maskValue = false)
    {
        var process = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process);
        var user = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        var machine = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);

        if (!string.IsNullOrWhiteSpace(process))
        {
            return maskValue ? "set in Process" : $"set in Process ({process.Trim()})";
        }

        if (!string.IsNullOrWhiteSpace(user))
        {
            return maskValue ? "set in User" : $"set in User ({user.Trim()})";
        }

        if (!string.IsNullOrWhiteSpace(machine))
        {
            return maskValue ? "set in Machine" : $"set in Machine ({machine.Trim()})";
        }

        return "missing";
    }

    private static string GetSetting(string name)
    {
        return FirstNonBlank(
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process),
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine));
    }

    private static string FirstNonBlank(params string?[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? string.Empty;
    }

    private static string GetString(JsonElement fields, string name)
    {
        return fields.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static string GetRenderedDescription(JsonElement root, JsonElement fields)
    {
        var renderedDescription = string.Empty;
        if (root.TryGetProperty("renderedFields", out var renderedFields)
            && renderedFields.TryGetProperty("description", out var renderedDescriptionElement)
            && renderedDescriptionElement.ValueKind != JsonValueKind.Null)
        {
            renderedDescription = renderedDescriptionElement.GetString() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(renderedDescription)
            && fields.TryGetProperty("description", out var descriptionElement))
        {
            renderedDescription = $"<pre>{WebUtility.HtmlEncode(ExtractPlainText(descriptionElement))}</pre>";
        }

        return renderedDescription;
    }

    private async Task<string> GetRenderedAcceptanceCriteriaAsync(JsonElement root, JsonElement fields)
    {
        var fieldNamesById = await GetFieldNamesByIdAsync();
        foreach (var field in fieldNamesById.Where(field => IsAcceptanceCriteriaField(field.Value)))
        {
            var renderedHtml = GetRenderedFieldHtml(root, fields, field.Key);
            if (!string.IsNullOrWhiteSpace(renderedHtml))
            {
                return renderedHtml;
            }
        }

        return string.Empty;
    }

    private static bool IsAcceptanceCriteriaField(string fieldName)
    {
        var normalized = Regex.Replace(fieldName, @"\s+", " ").Trim();
        return normalized.Contains("acceptance", StringComparison.OrdinalIgnoreCase)
            && normalized.Contains("criteria", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetRenderedFieldHtml(JsonElement root, JsonElement fields, string fieldId)
    {
        if (root.TryGetProperty("renderedFields", out var renderedFields)
            && renderedFields.TryGetProperty(fieldId, out var renderedElement)
            && renderedElement.ValueKind != JsonValueKind.Null)
        {
            return renderedElement.GetString() ?? string.Empty;
        }

        if (fields.TryGetProperty(fieldId, out var rawElement) && rawElement.ValueKind != JsonValueKind.Null)
        {
            var plainText = rawElement.ValueKind == JsonValueKind.String
                ? rawElement.GetString() ?? string.Empty
                : ExtractPlainText(rawElement);

            if (string.IsNullOrWhiteSpace(plainText) && rawElement.ValueKind is not JsonValueKind.Object and not JsonValueKind.Array)
            {
                plainText = rawElement.ToString();
            }

            return string.IsNullOrWhiteSpace(plainText)
                ? string.Empty
                : $"<pre>{WebUtility.HtmlEncode(plainText)}</pre>";
        }

        return string.Empty;
    }

    private static string PrepareRenderedStoryContent(string html, List<JiraAttachmentPreview> attachmentPreviews)
    {
        html = RemoveStruckThroughHtml(html);
        return InlineAttachmentImages(html, attachmentPreviews);
    }

    private static string BuildOptionalHtmlSection(string title, string html)
    {
        return string.IsNullOrWhiteSpace(html)
            ? string.Empty
            : $"<div class=\"section-title\">{WebUtility.HtmlEncode(title)}</div><div class=\"description\">{html}</div>";
    }

    private static string GetNestedString(JsonElement fields, string fieldName, string nestedName)
    {
        return fields.TryGetProperty(fieldName, out var value)
               && value.ValueKind == JsonValueKind.Object
               && value.TryGetProperty(nestedName, out var nested)
            ? nested.GetString() ?? string.Empty
            : string.Empty;
    }

    private static string GetFixVersions(JsonElement fields)
    {
        if (!fields.TryGetProperty("fixVersions", out var versions) || versions.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        return string.Join(", ", versions.EnumerateArray()
            .Select(version => version.TryGetProperty("name", out var name) ? name.GetString() : string.Empty)
            .Where(name => !string.IsNullOrWhiteSpace(name)));
    }

    private static string GetSprint(JsonElement fields)
    {
        if (!fields.TryGetProperty("customfield_10020", out var sprintValue) || sprintValue.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        return string.Join(", ", sprintValue.EnumerateArray()
            .Select(sprint => sprint.TryGetProperty("name", out var name) ? name.GetString() : string.Empty)
            .Where(name => !string.IsNullOrWhiteSpace(name)));
    }

    private static string GetStoryPoints(JsonElement fields)
    {
        if (!fields.TryGetProperty("customfield_10016", out var points) || points.ValueKind == JsonValueKind.Null)
        {
            return string.Empty;
        }

        return points.ValueKind == JsonValueKind.Number
            ? points.GetDecimal().ToString("0.##")
            : points.ToString();
    }

    private async Task<List<JiraAttachmentPreview>> BuildAttachmentPreviewsAsync(JsonElement fields)
    {
        var previews = new List<JiraAttachmentPreview>();
        if (!fields.TryGetProperty("attachment", out var attachments) || attachments.ValueKind != JsonValueKind.Array)
        {
            return previews;
        }

        foreach (var attachment in attachments.EnumerateArray())
        {
            var fileName = GetString(attachment, "filename");
            var mimeType = GetString(attachment, "mimeType");
            var contentUrl = GetString(attachment, "content");
            var thumbnailUrl = GetString(attachment, "thumbnail");
            var localImageUri = mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                ? await TryCacheAttachmentImageAsync(contentUrl, thumbnailUrl, fileName)
                : string.Empty;

            previews.Add(new JiraAttachmentPreview(fileName, mimeType, contentUrl, localImageUri));
        }

        return previews;
    }

    private static string InlineAttachmentImages(string renderedDescription, List<JiraAttachmentPreview> attachments)
    {
        foreach (var attachment in attachments.Where(item => item.IsImage && !string.IsNullOrWhiteSpace(item.LocalImageUri)))
        {
            var before = renderedDescription;
            var imageHtml = BuildInlineImageHtml(attachment);
            var encodedNamePattern = Regex.Escape(WebUtility.HtmlEncode(attachment.FileName));
            var plainNamePattern = Regex.Escape(attachment.FileName);
            var fileNamePattern = $"(?:{encodedNamePattern}|{plainNamePattern})";

            renderedDescription = Regex.Replace(
                renderedDescription,
                $@"(?is)<img\b(?=[^>]*(?:alt|title)=[""']{fileNamePattern}[""'])[^>]*>",
                imageHtml);

            if (before == renderedDescription)
            {
                renderedDescription = Regex.Replace(
                    renderedDescription,
                    $@"(?is)<a\b[^>]*(?:attachment|secure|thumbnail|content)[^>]*>\s*(?:<img\b[^>]*>\s*)?{fileNamePattern}?\s*</a>",
                    imageHtml);
            }

            attachment.WasRenderedInline = before != renderedDescription;
        }

        return renderedDescription;
    }

    private static string BuildAttachmentsHtml(List<JiraAttachmentPreview> attachments)
    {
        var remaining = attachments.Where(item => !item.WasRenderedInline).ToList();
        if (remaining.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        builder.AppendLine("<div class=\"section-title\">Attachments</div>");
        builder.AppendLine("<div class=\"attachments\">");

        foreach (var attachment in remaining)
        {
            var safeName = WebUtility.HtmlEncode(attachment.FileName);
            builder.AppendLine("<div class=\"attachment\">");
            if (attachment.IsImage && !string.IsNullOrWhiteSpace(attachment.LocalImageUri))
            {
                builder.AppendLine(BuildImageTag(attachment, "attachment-image"));
            }

            builder.AppendLine(string.IsNullOrWhiteSpace(attachment.ContentUrl)
                ? $"<strong>{safeName}</strong>"
                : $"<a href=\"{WebUtility.HtmlEncode(attachment.ContentUrl)}\">{safeName}</a>");
            builder.AppendLine("</div>");
        }

        builder.AppendLine("</div>");
        return builder.ToString();
    }

    private static string BuildInlineImageHtml(JiraAttachmentPreview attachment)
    {
        return $"<div class=\"inline-attachment\">{BuildImageTag(attachment, "inline-attachment-image")}<div class=\"caption\">{WebUtility.HtmlEncode(attachment.FileName)}</div></div>";
    }

    private static string BuildImageTag(JiraAttachmentPreview attachment, string cssClass)
    {
        return $"<img class=\"{cssClass}\" src=\"{WebUtility.HtmlEncode(attachment.LocalImageUri)}\" alt=\"{WebUtility.HtmlEncode(attachment.FileName)}\">";
    }

    private static string RemoveStruckThroughHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var cleaned = Regex.Replace(html, @"(?is)<\s*(s|strike|del)\b[^>]*>.*?<\s*/\s*\1\s*>", " ");
        cleaned = Regex.Replace(
            cleaned,
            @"(?is)<(?<tag>span|p|div|td|th|li)\b(?=[^>]*(?:text-decoration\s*:\s*line-through|line-through|ak-renderer-mark-strike|fabric-editor-block-mark))[^>]*>.*?<\s*/\s*\k<tag>\s*>",
            " ");
        return cleaned;
    }

    private async Task<string> TryCacheAttachmentImageAsync(string contentUrl, string thumbnailUrl, string fileName)
    {
        var localUri = await TryCacheAttachmentFileAsync(contentUrl, fileName);
        if (!string.IsNullOrWhiteSpace(localUri))
        {
            return localUri;
        }

        return await TryCacheAttachmentFileAsync(thumbnailUrl, fileName);
    }

    private async Task<string> TryCacheAttachmentFileAsync(string url, string fileName)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.Clear();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));

            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                return string.Empty;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync();
            const int maxCachedBytes = 10_000_000;
            if (bytes.Length == 0 || bytes.Length > maxCachedBytes)
            {
                return string.Empty;
            }

            var cacheFolder = Path.Combine(Path.GetTempPath(), "GeminiCliChatTester", "JiraAttachments");
            Directory.CreateDirectory(cacheFolder);

            var safeFileName = MakeSafeFileName(fileName);
            var cacheKey = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(url))).Substring(0, 16);
            var localPath = Path.Combine(cacheFolder, $"{cacheKey}_{safeFileName}");

            await File.WriteAllBytesAsync(localPath, bytes);
            return new Uri(localPath).AbsoluteUri;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string MakeSafeFileName(string fileName)
    {
        var cleaned = new string((string.IsNullOrWhiteSpace(fileName) ? "attachment" : fileName)
            .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)
            .ToArray());

        return string.IsNullOrWhiteSpace(cleaned) ? "attachment" : cleaned;
    }

    private static string ExtractPlainText(JsonElement element)
    {
        var builder = new StringBuilder();
        AppendPlainText(element, builder);
        return builder.ToString().Trim();
    }

    private static void AppendPlainText(JsonElement element, StringBuilder builder)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("text", out var text))
                {
                    builder.Append(text.GetString());
                }

                if (element.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                {
                    foreach (var child in content.EnumerateArray())
                    {
                        AppendPlainText(child, builder);
                    }

                    builder.AppendLine();
                }
                break;
            case JsonValueKind.Array:
                foreach (var child in element.EnumerateArray())
                {
                    AppendPlainText(child, builder);
                }
                break;
        }
    }

    private sealed class JiraAttachmentPreview
    {
        public JiraAttachmentPreview(string fileName, string mimeType, string contentUrl, string localImageUri)
        {
            FileName = fileName;
            MimeType = mimeType;
            ContentUrl = contentUrl;
            LocalImageUri = localImageUri;
        }

        public string FileName { get; }
        public string MimeType { get; }
        public string ContentUrl { get; }
        public string LocalImageUri { get; }
        public bool WasRenderedInline { get; set; }
        public bool IsImage => MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
    }
}
