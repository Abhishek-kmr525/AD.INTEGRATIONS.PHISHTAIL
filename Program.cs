using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

var projectDirectory = Directory.GetCurrentDirectory();
var sampleConfigPath = Path.Combine(projectDirectory, "appsettings.sample.json");
var localConfigPath = Path.Combine(projectDirectory, "appsettings.local.json");

AD.INTEGRATIONS.PHISHTAIL.ExporterSettings settings;

try
{
    settings = AD.INTEGRATIONS.PHISHTAIL.ExporterSettings.Load(localConfigPath);
}
catch (Exception ex)
{
    AD.INTEGRATIONS.PHISHTAIL.Logger.Error(ex.Message);
    AD.INTEGRATIONS.PHISHTAIL.Logger.Info($"Create '{localConfigPath}' from '{sampleConfigPath}' or set the required environment variables.");
    return 1;
}

try
{
    using var httpClient = new HttpClient();
    var token = await AD.INTEGRATIONS.PHISHTAIL.GraphAuth.GetAccessTokenAsync(httpClient, settings);
    httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    AD.INTEGRATIONS.PHISHTAIL.Logger.Info($"Connecting to tenant '{settings.TenantId}' and reading group '{settings.GroupObjectId}'.");
    var users = await AD.INTEGRATIONS.PHISHTAIL.GraphApiClient.GetGroupUsersAsync(httpClient, settings.GroupObjectId);

    if (users.Count == 0)
    {
        AD.INTEGRATIONS.PHISHTAIL.Logger.Info("No users were returned for the configured group.");
        return 0;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(settings.OutputCsvPath) ?? projectDirectory);
    await AD.INTEGRATIONS.PHISHTAIL.CsvExporter.WriteUsersAsync(settings.OutputCsvPath, users);

    AD.INTEGRATIONS.PHISHTAIL.Logger.Info($"Export complete. {users.Count} users written to '{settings.OutputCsvPath}'.");
    return 0;
}
catch (Exception ex)
{
    AD.INTEGRATIONS.PHISHTAIL.Logger.Error($"Export failed: {ex.Message}");
    return 1;
}

namespace AD.INTEGRATIONS.PHISHTAIL
{
internal sealed record ExporterSettings(
    string TenantId,
    string ClientId,
    string ClientSecret,
    string GroupObjectId,
    string OutputCsvPath)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static ExporterSettings Load(string localConfigPath)
    {
        ExporterSettings? fileSettings = null;

        if (File.Exists(localConfigPath))
        {
            var json = File.ReadAllText(localConfigPath);
            fileSettings = JsonSerializer.Deserialize<ExporterSettings>(json, JsonOptions);
        }

        var tenantId = ReadValue("ADG_TENANT_ID", fileSettings?.TenantId);
        var clientId = ReadValue("ADG_CLIENT_ID", fileSettings?.ClientId);
        var clientSecret = ReadValue("ADG_CLIENT_SECRET", fileSettings?.ClientSecret);
        var groupObjectId = ReadValue("ADG_GROUP_OBJECT_ID", fileSettings?.GroupObjectId);
        var outputCsvPath = ReadValue(
            "ADG_OUTPUT_CSV_PATH",
            fileSettings?.OutputCsvPath,
            Path.Combine(Directory.GetCurrentDirectory(), "output", "employees.csv"));

        return new ExporterSettings(tenantId, clientId, clientSecret, groupObjectId, outputCsvPath);
    }

    private static string ReadValue(string environmentVariableName, string? configuredValue, string? fallback = null)
    {
        var value = Environment.GetEnvironmentVariable(environmentVariableName);

        if (string.IsNullOrWhiteSpace(value))
        {
            value = configuredValue;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            value = fallback;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Missing required setting '{environmentVariableName}'.");
        }

        return value;
    }
}

internal static class Logger
{
    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        Console.WriteLine($"{DateTimeOffset.UtcNow:O} [{level}] {message}");
    }
}

internal static class GraphAuth
{
    public static async Task<string> GetAccessTokenAsync(HttpClient httpClient, ExporterSettings settings)
    {
        var tokenEndpoint = $"https://login.microsoftonline.com/{settings.TenantId}/oauth2/v2.0/token";
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = settings.ClientId,
                ["client_secret"] = settings.ClientSecret,
                ["scope"] = "https://graph.microsoft.com/.default",
                ["grant_type"] = "client_credentials"
            })
        };

        using var response = await httpClient.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Token request failed ({(int)response.StatusCode}): {content}");
        }

        using var document = JsonDocument.Parse(content);
        if (!document.RootElement.TryGetProperty("access_token", out var accessTokenElement))
        {
            throw new InvalidOperationException("Token response did not include an access token.");
        }

        return accessTokenElement.GetString()
            ?? throw new InvalidOperationException("Access token was empty.");
    }
}

internal static class GraphApiClient
{
    private const string SelectFields =
        "id,displayName,givenName,surname,userPrincipalName,mail,employeeId,department,jobTitle,officeLocation,mobilePhone,businessPhones,accountEnabled,companyName,city,country,createdDateTime";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static async Task<List<GraphUser>> GetGroupUsersAsync(HttpClient httpClient, string groupObjectId)
    {
        var users = new List<GraphUser>();
        var nextUrl =
            $"https://graph.microsoft.com/v1.0/groups/{groupObjectId}/members/microsoft.graph.user?$select={Uri.EscapeDataString(SelectFields)}&$top=999";

        while (!string.IsNullOrWhiteSpace(nextUrl))
        {
            using var response = await httpClient.GetAsync(nextUrl);
            var content = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Graph request failed ({(int)response.StatusCode}): {content}");
            }

            var page = JsonSerializer.Deserialize<GraphPage>(content, JsonOptions)
                ?? throw new InvalidOperationException("Graph returned an unreadable response.");

            if (page.Value is not null)
            {
                users.AddRange(page.Value);
            }

            nextUrl = page.NextLink;
        }

        return users
            .OrderBy(user => user.DisplayName ?? user.UserPrincipalName ?? user.Mail ?? user.Id)
            .ToList();
    }
}

internal static class CsvExporter
{
    private static readonly string[] Headers =
    [
        "Id",
        "DisplayName",
        "GivenName",
        "Surname",
        "UserPrincipalName",
        "Mail",
        "EmployeeId",
        "Department",
        "JobTitle",
        "OfficeLocation",
        "MobilePhone",
        "BusinessPhones",
        "AccountEnabled",
        "CompanyName",
        "City",
        "Country",
        "CreatedDateTime"
    ];

    public static async Task WriteUsersAsync(string outputPath, IReadOnlyCollection<GraphUser> users)
    {
        await using var stream = File.Create(outputPath);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        await writer.WriteLineAsync(string.Join(",", Headers));

        foreach (var user in users)
        {
            var row = new[]
            {
                Escape(user.Id),
                Escape(user.DisplayName),
                Escape(user.GivenName),
                Escape(user.Surname),
                Escape(user.UserPrincipalName),
                Escape(user.Mail),
                Escape(user.EmployeeId),
                Escape(user.Department),
                Escape(user.JobTitle),
                Escape(user.OfficeLocation),
                Escape(user.MobilePhone),
                Escape(user.BusinessPhones is { Count: > 0 } ? string.Join(" | ", user.BusinessPhones) : string.Empty),
                Escape(user.AccountEnabled?.ToString()),
                Escape(user.CompanyName),
                Escape(user.City),
                Escape(user.Country),
                Escape(user.CreatedDateTime?.ToString("O"))
            };

            await writer.WriteLineAsync(string.Join(",", row));
        }
    }

    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}

internal sealed class GraphPage
{
    [JsonPropertyName("value")]
    public List<GraphUser>? Value { get; init; }

    [JsonPropertyName("@odata.nextLink")]
    public string? NextLink { get; init; }
}

internal sealed class GraphUser
{
    public string? Id { get; init; }
    public string? DisplayName { get; init; }
    public string? GivenName { get; init; }
    public string? Surname { get; init; }
    public string? UserPrincipalName { get; init; }
    public string? Mail { get; init; }
    public string? EmployeeId { get; init; }
    public string? Department { get; init; }
    public string? JobTitle { get; init; }
    public string? OfficeLocation { get; init; }
    public string? MobilePhone { get; init; }
    public List<string>? BusinessPhones { get; init; }
    public bool? AccountEnabled { get; init; }
    public string? CompanyName { get; init; }
    public string? City { get; init; }
    public string? Country { get; init; }
    public DateTimeOffset? CreatedDateTime { get; init; }
}
}
