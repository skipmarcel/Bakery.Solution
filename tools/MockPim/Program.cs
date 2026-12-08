// A stand-in for a real PIM (product information) and DAM (digital asset) system,
// so the Bakery sync can be developed and demoed locally. The PIM endpoints follow
// the shape of Akeneo's REST API: OAuth client-credentials tokens, paginated product
// lists with `_links.next`, and attribute values grouped by locale and channel.
// The DAM endpoint returns Cloudinary-style asset metadata. All data is in memory.

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var config = app.Configuration;
string clientId = config["MockPim:ClientId"] ?? "bakery-sync";
string clientSecret = config["MockPim:ClientSecret"] ?? "local-dev-secret";
string damApiKey = config["MockPim:DamApiKey"] ?? "local-dam-key";

var tokens = new ConcurrentDictionary<string, DateTimeOffset>();
var products = new ConcurrentDictionary<string, PimProduct>(SeedData.Products().ToDictionary(p => p.Identifier));

// ---------------- PIM: authentication ----------------

// POST /api/oauth/v1/token  (Basic auth with client id/secret, grant_type=client_credentials)
app.MapPost("/api/oauth/v1/token", async (HttpRequest request) =>
{
    var auth = request.Headers.Authorization.ToString();
    var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{clientSecret}"));
    if (auth != expected)
        return Results.Json(new { code = 401, message = "Invalid client credentials" }, statusCode: 401);

    var form = await request.ReadFormAsync();
    if (form["grant_type"] != "client_credentials")
        return Results.Json(new { code = 400, message = "Unsupported grant_type" }, statusCode: 400);

    var token = Convert.ToHexString(Guid.NewGuid().ToByteArray()).ToLowerInvariant();
    tokens[token] = DateTimeOffset.UtcNow.AddHours(1);
    return Results.Json(new { access_token = token, expires_in = 3600, token_type = "bearer" });
});

bool IsAuthorized(HttpRequest request)
{
    var auth = request.Headers.Authorization.ToString();
    return auth.StartsWith("Bearer ", StringComparison.Ordinal)
        && tokens.TryGetValue(auth["Bearer ".Length..], out var expires)
        && expires > DateTimeOffset.UtcNow;
}

// ---------------- PIM: products ----------------

// GET /api/rest/v1/products?limit=10&page=1&search={"updated":[{"operator":">","value":"2026-12-01 00:00:00"}]}
app.MapGet("/api/rest/v1/products", (HttpRequest request, int? page, int? limit, string? search) =>
{
    if (!IsAuthorized(request))
        return Results.Json(new { code = 401, message = "The access token provided is invalid." }, statusCode: 401);

    int pageNumber = Math.Max(page ?? 1, 1);
    int pageSize = Math.Clamp(limit ?? 10, 1, 100);

    DateTimeOffset? updatedAfter = null;
    if (!string.IsNullOrEmpty(search))
    {
        try
        {
            var filter = JsonNode.Parse(search)?["updated"]?[0];
            if (filter?["operator"]?.GetValue<string>() == ">")
                updatedAfter = DateTimeOffset.Parse(filter["value"]!.GetValue<string>() + "Z");
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return Results.Json(new { code = 422, message = "Invalid search filter." }, statusCode: 422);
        }
    }

    var matching = products.Values
        .Where(p => updatedAfter is null || p.Updated > updatedAfter)
        .OrderBy(p => p.Identifier)
        .ToList();

    var items = matching.Skip((pageNumber - 1) * pageSize).Take(pageSize).Select(p => p.ToJson()).ToList();
    bool hasNext = pageNumber * pageSize < matching.Count;

    string Link(int n) =>
        $"{request.Scheme}://{request.Host}/api/rest/v1/products?page={n}&limit={pageSize}"
        + (search is null ? "" : "&search=" + Uri.EscapeDataString(search));

    var links = new JsonObject
    {
        ["self"] = new JsonObject { ["href"] = Link(pageNumber) },
        ["first"] = new JsonObject { ["href"] = Link(1) },
    };
    if (hasNext) links["next"] = new JsonObject { ["href"] = Link(pageNumber + 1) };

    return Results.Json(new JsonObject
    {
        ["_links"] = links,
        ["current_page"] = pageNumber,
        ["_embedded"] = new JsonObject { ["items"] = new JsonArray(items.ToArray<JsonNode?>()) },
    });
});

// PATCH /api/rest/v1/products/{identifier}  - simulate a merchandiser editing a product in the PIM.
// Body: { "name": "...", "description": "...", "price": "5.50", "enabled": true }
app.MapMethods("/api/rest/v1/products/{identifier}", ["PATCH"], (HttpRequest request, string identifier, ProductEdit edit) =>
{
    if (!IsAuthorized(request))
        return Results.Json(new { code = 401, message = "The access token provided is invalid." }, statusCode: 401);
    if (!products.TryGetValue(identifier, out var product))
        return Results.Json(new { code = 404, message = $"Product \"{identifier}\" does not exist." }, statusCode: 404);

    products[identifier] = product with
    {
        Name = edit.Name ?? product.Name,
        Description = edit.Description ?? product.Description,
        Price = edit.Price ?? product.Price,
        Enabled = edit.Enabled ?? product.Enabled,
        Updated = DateTimeOffset.UtcNow,
    };
    return Results.NoContent();
});

// ---------------- DAM: assets ----------------

// GET /dam/v1/assets/{code}  (X-Api-Key header)
app.MapGet("/dam/v1/assets/{code}", (HttpRequest request, string code) =>
{
    if (request.Headers["X-Api-Key"] != damApiKey)
        return Results.Json(new { error = new { message = "Invalid API key" } }, statusCode: 401);
    if (!SeedData.ImageCodes.Contains(code))
        return Results.Json(new { error = new { message = $"Resource not found - {code}" } }, statusCode: 404);

    return Results.Json(new
    {
        public_id = $"bakery/{code}",
        format = "jpg",
        width = 1200,
        height = 1200,
        secure_url = $"https://images.example.com/bakery/{code}.jpg",
    });
});

app.MapGet("/", () => "Mock PIM/DAM is running. See README for endpoints.");
app.MapGet("/health", () => "Healthy");

app.Run();

// ---------------- Data ----------------

record ProductEdit(string? Name, string? Description, string? Price, bool? Enabled);

/// <summary>Simplified product; ToJson() renders it in Akeneo's attribute-value format.</summary>
record PimProduct(
    string Identifier, bool Enabled, string Family,
    string Name, string? NameEs, string? Description,
    string? Price, string Currency, string? ImageCode, DateTimeOffset Updated)
{
    public JsonObject ToJson()
    {
        static JsonObject Value(JsonNode? data, string? locale = null, string? scope = null) =>
            new() { ["locale"] = locale, ["scope"] = scope, ["data"] = data };

        var values = new JsonObject
        {
            ["name"] = new JsonArray(
                new JsonNode?[] { Value(Name, "en_US") }
                    .Concat(NameEs is null ? [] : [Value(NameEs, "es_MX")]).ToArray()),
        };
        if (Description is not null)
            values["description"] = new JsonArray(Value(Description, "en_US", "ecommerce"));
        if (Price is not null)
            values["price"] = new JsonArray(Value(new JsonArray(new JsonObject { ["amount"] = Price, ["currency"] = Currency })));
        if (ImageCode is not null)
            values["main_image"] = new JsonArray(Value(ImageCode));

        return new JsonObject
        {
            ["identifier"] = Identifier,
            ["enabled"] = Enabled,
            ["family"] = Family,
            ["categories"] = new JsonArray(Family),
            ["values"] = values,
            ["created"] = "2026-01-15T09:00:00+00:00",
            ["updated"] = Updated.ToString("yyyy-MM-ddTHH:mm:sszzz"),
        };
    }
}

static class SeedData
{
    public static readonly HashSet<string> ImageCodes =
    [
        "bread-loaf", "fruit-pastry", "sourdough-boule", "baguette", "croissant",
        "cinnamon-roll", "blueberry-muffin", "rye-loaf", "focaccia", "stollen",
    ];

    public static IEnumerable<PimProduct> Products()
    {
        var t = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        return
        [
            new("BREAD-LOAF", true, "breads", "Country White Loaf", "Pan Blanco", "Our classic loaf, baked fresh every morning.", "5.00", "USD", "bread-loaf", t),
            new("FRUIT-PASTRY", true, "pastries", "Seasonal Fruit Danish", "Danés de Fruta", "Flaky pastry topped with seasonal fruit.", "2.00", "USD", "fruit-pastry", t.AddHours(1)),
            new("SOURDOUGH-BOULE", true, "breads", "Sourdough Boule", null, "Naturally leavened, 24-hour ferment.", "8.00", "USD", "sourdough-boule", t.AddHours(2)),
            new("BAGUETTE", true, "breads", "French Baguette", "Baguette Francesa", "Crisp crust, airy crumb.", "4.00", "USD", "baguette", t.AddHours(3)),
            new("CROISSANT", true, "pastries", "Butter Croissant", "Cuernito de Mantequilla", "Laminated with cultured butter.", "3.25", "USD", "croissant", t.AddHours(4)),
            new("CINNAMON-ROLL", true, "pastries", "Cinnamon Roll", null, "Brown sugar, cinnamon, cream cheese icing.", "3.75", "USD", "cinnamon-roll", t.AddHours(5)),
            new("BLUEBERRY-MUFFIN", true, "pastries", "Blueberry Muffin", "Panqué de Mora Azul", null, "2.75", "USD", "blueberry-muffin", t.AddHours(6)),
            new("RYE-LOAF", true, "breads", "Seeded Rye Loaf", null, "Caraway-seeded rye.", "6.50", "USD", "rye-loaf", t.AddHours(7)),
            new("FOCACCIA", true, "breads", "Rosemary Focaccia", null, "Olive oil, rosemary, flaky salt.", "7.00", "USD", "focaccia", t.AddHours(8)),
            // Data-quality cases a real sync has to handle:
            new("SEASONAL-PIE", true, "pies", "Pumpkin Pie", null, "Coming soon: price not set yet.", null, "USD", null, t.AddHours(9)),
            new("CHOC-CHIP-COOKIE", true, "cookies", "Chocolate Chip Cookie", null, "Priced for the EU store only.", "1.80", "EUR", "missing-image", t.AddHours(10)),
            new("STOLLEN", false, "breads", "Holiday Stollen", null, "Seasonal: currently disabled.", "12.00", "USD", "stollen", t.AddHours(11)),
        ];
    }
}
