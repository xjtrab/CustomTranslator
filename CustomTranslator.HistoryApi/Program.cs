using CustomTranslator.HistoryApi;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

string connString = Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? builder.Configuration.GetConnectionString("TranslatorDatabase")
    ?? "Host=motobook-db;Port=5432;Database=customtranslator;Username=postgres;Password=postgres";

string apiKey = (Environment.GetEnvironmentVariable("HISTORY_API_KEY") ?? string.Empty).Trim();

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connString));
builder.Services.AddSingleton<HistoryRepository>();
builder.Services.AddSingleton<EmailService>();
builder.Services.AddSingleton<WeeklyQuizJobRunner>();
builder.Services.AddHostedService<WeeklyQuizScheduler>();

var app = builder.Build();

// Ensure PostgreSQL schema exists on startup
using (var scope = app.Services.CreateScope())
{
    var repo = scope.ServiceProvider.GetRequiredService<HistoryRepository>();
    await repo.EnsureSchemaAsync();
}

bool CheckKey(HttpContext ctx)
{
    if (string.IsNullOrEmpty(apiKey)) return true;
    return ctx.Request.Headers.TryGetValue("X-Api-Key", out var provided) &&
           string.Equals(provided.ToString(), apiKey, StringComparison.Ordinal);
}

app.MapGet("/health", async (HistoryRepository repo, EmailService email) =>
{
    var (_, total) = await repo.ListAsync(null, 1, 0);
    return Results.Ok(new
    {
        status = "ok",
        database = "postgresql",
        totalRecords = total,
        smtpConfigured = email.IsConfigured,
        schedule = "Saturday 08:00 Asia/Shanghai",
        recipient = email.DefaultRecipient
    });
});

app.MapPost("/api/history", async (HttpContext ctx, HistoryItemIn item, HistoryRepository repo) =>
{
    if (!CheckKey(ctx)) return Results.Unauthorized();
    int saved = await repo.UpsertManyAsync([item]);
    return Results.Ok(new { saved });
});

app.MapPost("/api/history/batch", async (HttpContext ctx, BatchHistoryIn payload, HistoryRepository repo) =>
{
    if (!CheckKey(ctx)) return Results.Unauthorized();
    int saved = await repo.UpsertManyAsync(payload.Items ?? []);
    return Results.Ok(new { saved });
});

app.MapGet("/api/history", async (HttpContext ctx, HistoryRepository repo, string? q = null, int limit = 100, int offset = 0) =>
{
    if (!CheckKey(ctx)) return Results.Unauthorized();
    var (items, total) = await repo.ListAsync(q, limit, offset);
    return Results.Ok(new { total, items });
});

app.MapDelete("/api/history/{id}", async (HttpContext ctx, string id, HistoryRepository repo) =>
{
    if (!CheckKey(ctx)) return Results.Unauthorized();
    bool deleted = await repo.DeleteAsync(id);
    return deleted ? Results.Ok(new { deleted = true }) : Results.NotFound();
});

app.MapGet("/api/quiz/preview.pdf", async (HttpContext ctx, WeeklyQuizJobRunner runner, int? days = null, int? maxWords = null) =>
{
    if (!CheckKey(ctx)) return Results.Unauthorized();
    var result = await runner.RunAsync(sendMail: false, days, maxWords);
    return Results.File(result.PdfPath, "application/pdf", result.FileName);
});

app.MapPost("/api/quiz/send", async (HttpContext ctx, WeeklyQuizJobRunner runner, int? days = null, int? maxWords = null) =>
{
    if (!CheckKey(ctx)) return Results.Unauthorized();
    var result = await runner.RunAsync(sendMail: true, days, maxWords);
    return Results.Ok(result);
});

app.Run();
