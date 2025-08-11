using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using PayStream.Domain;
using PayStream.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Config (env overrides)
var conn = builder.Configuration.GetConnectionString("Default")
           ?? Environment.GetEnvironmentVariable("ConnectionStrings__Default")
           ?? "Server=localhost,1433;Database=PayStream;User Id=sa;Password=Your_password123;TrustServerCertificate=true;";
var jwtSecret = builder.Configuration["Jwt:Secret"]
                ?? Environment.GetEnvironmentVariable("JWT_SECRET")
                ?? "dev-secret";

// Services
builder.Services.AddDbContext<PayStreamDbContext>(opt => opt.UseSqlServer(conn));
builder.Services.AddScoped<IEventBus>(_ => new FileEventBus(Path.Combine(AppContext.BaseDirectory, "outbox.jsonl")));

// Auth: HS256 demo -> RS256 in prod
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("transfer.read", p => p.RequireAssertion(ctx => HasScope(ctx, "transfer:read")));
    options.AddPolicy("transfer.write", p => p.RequireAssertion(ctx => HasScope(ctx, "transfer:write")));
});

// Rate limiting: ~60 req/min/IP
builder.Services.AddRateLimiter(_ => _.AddFixedWindowLimiter("default", options =>
{
    options.PermitLimit = 60;
    options.Window = TimeSpan.FromMinutes(1);
    options.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    options.QueueLimit = 0;
}));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "PayStream API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme.",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            new List<string> ()
        }
    });
});

var app = builder.Build();

// Auto-migrate (dev convenience)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PayStreamDbContext>();
    db.Database.Migrate();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/healthz", () => Results.Ok(new { status = "ok", utc = DateTime.UtcNow }));

// Create transfer (idempotent)
app.MapPost("/transfers", async (TransferCreateDto dto, HttpContext http, PayStreamDbContext db, IEventBus bus) =>
{
    if (!http.User.Identity?.IsAuthenticated ?? true) return Results.Unauthorized();
    var auth = await AuthorizeAsync(http, "transfer.write");
    if (!auth) return Results.Forbid();

    string? idem = http.Request.Headers["Idempotency-Key"];
    string? idemHash = null;
    if (!string.IsNullOrWhiteSpace(idem))
    {
        idemHash = Sha256Hex(idem);
        var existingKey = await db.IdempotencyKeys.AsNoTracking().FirstOrDefaultAsync(x => x.KeyHash == idemHash);
        if (existingKey is not null)
        {
            var existing = await db.Transfers.FindAsync(existingKey.TransferId);
            return existing is null ? Results.Problem("Idempotency key points to missing transfer.") : Results.Ok(existing);
        }
    }

    var t = new Transfer
    {
        FromAccount = dto.FromAccount,
        ToAccount = dto.ToAccount,
        Amount = dto.Amount,
        Currency = dto.Currency,
        Status = TransferStatus.Pending
    };

    db.Transfers.Add(t);
    await db.SaveChangesAsync();

    if (idemHash is not null)
    {
        db.IdempotencyKeys.Add(new IdempotencyKey { KeyHash = idemHash, TransferId = t.Id });
        await db.SaveChangesAsync();
    }

    await bus.PublishAsync("paystream.transfer.created", new
    {
        t.Id, t.FromAccount, t.ToAccount, t.Amount, t.Currency, t.Status, t.CreatedUtc
    });

    return Results.Created($"/transfers/{t.Id}", t);
})
.WithOpenApi()
.RequireRateLimiting("default")
.WithTags("Transfers");

app.MapGet("/transfers/{id:int}", async (int id, HttpContext http, PayStreamDbContext db) =>
{
    var auth = await AuthorizeAsync(http, "transfer.read");
    if (!auth) return Results.Forbid();

    var t = await db.Transfers.FindAsync(id);
    return t is null ? Results.NotFound() : Results.Ok(t);
})
.WithOpenApi()
.WithTags("Transfers");

app.Run();

static bool HasScope(AuthorizationHandlerContext ctx, string scope)
{
    var claims = ctx.User.FindAll("scope").Select(c => c.Value).ToList();
    return claims.Any(v => v.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(scope));
}

static async Task<bool> AuthorizeAsync(HttpContext http, string policy)
{
    var auth = http.RequestServices.GetRequiredService<IAuthorizationService>();
    var result = await auth.AuthorizeAsync(http.User, policy);
    return result.Succeeded;
}

static string Sha256Hex(string input)
{
    using var sha = SHA256.Create();
    var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
    return Convert.ToHexString(bytes).ToLowerInvariant();
}