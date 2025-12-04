using System.Text.Json;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;

namespace Company.Function;

public class HttpTrigger1
{
    private readonly ILogger<HttpTrigger1> _logger;
    private readonly BoatDbContext _db;
    private const string ApiKeyHeader = "x-api-key";
    private const string KeyVaultUrl = "https://prod-api-secrets-kv.vault.azure.net/";
    private const string SecretName = "boat-api-key";
    private readonly SecretClient _secretClient;
    private string? _cachedApiKey;

    public HttpTrigger1(ILogger<HttpTrigger1> logger, BoatDbContext db)
    {
        _logger = logger;
        _db = db;
        _secretClient = new SecretClient(new Uri(KeyVaultUrl), new DefaultAzureCredential());
    }

    private async Task<bool> IsAuthorizedAsync(HttpRequest req)
    {
        if (!req.Headers.TryGetValue(ApiKeyHeader, out var providedKey))
            return false;

        // Cache the API key for performance
        if (string.IsNullOrEmpty(_cachedApiKey))
        {
            try
            {
                KeyVaultSecret secret = await _secretClient.GetSecretAsync(SecretName);
                _cachedApiKey = secret.Value;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve API key from Key Vault");
                return false;
            }
        }
        return !string.IsNullOrEmpty(_cachedApiKey) && providedKey == _cachedApiKey;
    }

    [Function("CreateBoat")]
    public async Task<IActionResult> CreateBoat([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "boats")] HttpRequest req)
    {
        if (!await IsAuthorizedAsync(req))
            return new UnauthorizedResult();

        string body = await new StreamReader(req.Body).ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(body))
            return new BadRequestObjectResult(new { error = "Empty body" });

        Boat? boat;
        try
        {
            boat = JsonSerializer.Deserialize<Boat>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to deserialize boat");
            return new BadRequestObjectResult(new { error = "Invalid JSON" });
        }

        if (boat == null || string.IsNullOrWhiteSpace(boat.HIN))
            return new BadRequestObjectResult(new { error = "Boat HIN (unique identifier) is required" });

        // Check for duplicate HIN
        if (await _db.Boats.AnyAsync(b => b.HIN == boat.HIN))
            return new BadRequestObjectResult(new { error = "Boat with the same HIN already exists" });

        // Ensure flags are not set on creation
        boat.InvalidHIN = false;
        boat.NeedsWorkDone = false;
        // Remove ContactInfo if present in deserialized object
        // (no assignment needed)
        _db.Boats.Add(boat);
        await _db.SaveChangesAsync();

        var location = $"/api/boats/{boat.HIN}";
        var resultObj = new { message = "Created", boat, link = location };
        return new CreatedResult(location, resultObj);
    }

    [Function("GetBoats")]
    public async Task<IActionResult> GetBoats([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "boats")] HttpRequest req)
    {
        if (!await IsAuthorizedAsync(req))
            return new UnauthorizedResult();

        var boats = await _db.Boats
            .Select(b => new { b.Make, b.Model, b.HIN, b.Year, b.Description, link = $"/api/boats/{b.HIN}" })
            .ToListAsync();
        return new OkObjectResult(boats);
    }

    [Function("UpdateBoat")]
    public async Task<IActionResult> UpdateBoat([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "boats/{hin}")] HttpRequest req, string hin)
    {
        if (!await IsAuthorizedAsync(req))
            return new UnauthorizedResult();

        if (string.IsNullOrWhiteSpace(hin))
            return new BadRequestObjectResult(new { error = "HIN is required in route" });

        string body = await new StreamReader(req.Body).ReadToEndAsync();
        Boat? updated;
        try
        {
            updated = JsonSerializer.Deserialize<Boat>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return new BadRequestObjectResult(new { error = "Invalid JSON" });
        }

        if (updated == null)
            return new BadRequestObjectResult(new { error = "Invalid payload" });

        var boat = await _db.Boats.FirstOrDefaultAsync(b => b.HIN == hin);
        if (boat == null)
            return new NotFoundObjectResult(new { error = "Boat not found" });

        if (!string.IsNullOrWhiteSpace(updated.HIN) && !string.Equals(updated.HIN, hin, StringComparison.OrdinalIgnoreCase))
            return new BadRequestObjectResult(new { error = "HIN in payload does not match route" });

        boat.Make = updated.Make;
        boat.Model = updated.Model;
        boat.Year = updated.Year;
        boat.Description = updated.Description;
        boat.SizeFt = updated.SizeFt;
        boat.HorsePower = updated.HorsePower;
        // Remove ContactInfo assignment
        // Do not set validation flags on update
        boat.InvalidHIN = false;
        boat.NeedsWorkDone = false;

        await _db.SaveChangesAsync();

        var location = $"/api/boats/{hin}";
        return new OkObjectResult(new { message = "Updated", boat, link = location });
    }

    [Function("DeleteBoat")]
    public async Task<IActionResult> DeleteBoat([HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "boats/{hin}")] HttpRequest req, string hin)
    {
        if (!await IsAuthorizedAsync(req))
            return new UnauthorizedResult();

        if (string.IsNullOrWhiteSpace(hin))
            return new BadRequestObjectResult(new { error = "HIN is required in route" });

        var boat = await _db.Boats.FirstOrDefaultAsync(b => b.HIN == hin);
        if (boat == null)
            return new NotFoundObjectResult(new { error = "Boat not found" });

        _db.Boats.Remove(boat);
        await _db.SaveChangesAsync();
        return new OkObjectResult(new { message = "Deleted", link = $"/api/boats/{hin}" });
    }

    [Function("ValidateBoats")]
    public async Task<IActionResult> ValidateBoats(
        [HttpTrigger(AuthorizationLevel.Anonymous, "patch", Route = "api/boats/validate")] HttpRequest req)
    {
        if (!await IsAuthorizedAsync(req))
            return new UnauthorizedResult();

        int updatedCount = 0;
        var now = DateTime.UtcNow;
        var boats = await _db.Boats.ToListAsync();
        foreach (var b in boats)
        {
            bool updated = false;
            // Flag invalid HIN if not exactly 10 chars
            if (string.IsNullOrWhiteSpace(b.HIN) || b.HIN.Length != 10)
            {
                if (!b.InvalidHIN) { b.InvalidHIN = true; updated = true; }
            }
            else if (b.InvalidHIN)
            {
                b.InvalidHIN = false; updated = true;
            }
            // Flag needs work if year is older than 2000
            if (b.Year < 2000)
            {
                if (!b.NeedsWorkDone) { b.NeedsWorkDone = true; updated = true; }
            }
            else if (b.NeedsWorkDone)
            {
                b.NeedsWorkDone = false; updated = true;
            }
            if (updated) updatedCount++;
        }
        await _db.SaveChangesAsync();
        var response = new
        {
            updatedCount,
            timestamp = now.ToString("o")
        };
        return new OkObjectResult(response);
    }

    private bool IsValidEmail(string email)
    {
        try
        {
            var addr = new System.Net.Mail.MailAddress(email);
            return addr.Address == email;
        }
        catch
        {
            return false;
        }
    }
}
