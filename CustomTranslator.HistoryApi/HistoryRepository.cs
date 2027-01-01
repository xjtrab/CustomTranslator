using System.Text.RegularExpressions;
using Npgsql;

namespace CustomTranslator.HistoryApi;

public sealed class HistoryRepository
{
    private readonly NpgsqlDataSource _dataSource;

    // Short English words or phrases (<= 4 words)
    private static readonly Regex EnglishWordRegex = new(
        @"^[A-Za-z][A-Za-z\s'\-]{1,60}$",
        RegexOptions.Compiled);

    public HistoryRepository(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS translation_history (
                id TEXT PRIMARY KEY,
                from_lang TEXT NOT NULL,
                to_lang TEXT NOT NULL,
                source_text TEXT NOT NULL,
                translated_text TEXT NOT NULL,
                latency_ms BIGINT NOT NULL DEFAULT 0,
                hit_count INTEGER NOT NULL DEFAULT 1,
                created_at TIMESTAMPTZ NOT NULL,
                updated_at TIMESTAMPTZ NOT NULL,
                CONSTRAINT uq_history_pair UNIQUE (from_lang, to_lang, source_text)
            );
            CREATE INDEX IF NOT EXISTS idx_history_updated_at ON translation_history (updated_at DESC);

            CREATE TABLE IF NOT EXISTS quiz_logs (
                id TEXT PRIMARY KEY,
                created_at TIMESTAMPTZ NOT NULL,
                word_count INTEGER NOT NULL,
                pdf_path TEXT NOT NULL,
                emailed_to TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL,
                message TEXT NOT NULL DEFAULT ''
            );
            """;

        await using var cmd = _dataSource.CreateCommand(sql);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> UpsertManyAsync(IEnumerable<HistoryItemIn> items, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO translation_history
                (id, from_lang, to_lang, source_text, translated_text, latency_ms, hit_count, created_at, updated_at)
            VALUES
                (@id, @from_lang, @to_lang, @source_text, @translated_text, @latency_ms, 1, @ts, @ts)
            ON CONFLICT (from_lang, to_lang, source_text) DO UPDATE SET
                translated_text = EXCLUDED.translated_text,
                latency_ms = EXCLUDED.latency_ms,
                hit_count = translation_history.hit_count + 1,
                updated_at = EXCLUDED.updated_at;
            """;

        int saved = 0;
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        foreach (var raw in items)
        {
            string src = (raw.SourceText ?? string.Empty).Trim();
            string dst = (raw.TranslatedText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(src) || string.IsNullOrEmpty(dst))
                continue;

            string id = string.IsNullOrWhiteSpace(raw.Id) ? Guid.NewGuid().ToString("N") : raw.Id.Trim();
            string fromLang = string.IsNullOrWhiteSpace(raw.FromLang) ? "en" : raw.FromLang.Trim();
            string toLang = string.IsNullOrWhiteSpace(raw.ToLang) ? "zh-Hans" : raw.ToLang.Trim();
            long latencyMs = Math.Max(0, raw.LatencyMs);
            DateTimeOffset ts = (raw.Timestamp ?? DateTimeOffset.UtcNow).ToUniversalTime();

            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("from_lang", fromLang);
            cmd.Parameters.AddWithValue("to_lang", toLang);
            cmd.Parameters.AddWithValue("source_text", src);
            cmd.Parameters.AddWithValue("translated_text", dst);
            cmd.Parameters.AddWithValue("latency_ms", latencyMs);
            cmd.Parameters.AddWithValue("ts", ts);
            await cmd.ExecuteNonQueryAsync(ct);
            saved++;
        }

        return saved;
    }

    public async Task<(List<HistoryRecord> Items, long Total)> ListAsync(
        string? query, int limit = 100, int offset = 0, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 500);
        offset = Math.Max(0, offset);
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        string like = hasQuery ? $"%{query!.Trim()}%" : string.Empty;

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        long total;
        await using (var countCmd = new NpgsqlCommand(
            hasQuery
                ? "SELECT COUNT(*) FROM translation_history WHERE source_text ILIKE @q OR translated_text ILIKE @q"
                : "SELECT COUNT(*) FROM translation_history",
            conn))
        {
            if (hasQuery) countCmd.Parameters.AddWithValue("q", like);
            total = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));
        }

        string listSql = hasQuery
            ? """
              SELECT id, from_lang, to_lang, source_text, translated_text, latency_ms, hit_count, created_at, updated_at
              FROM translation_history
              WHERE source_text ILIKE @q OR translated_text ILIKE @q
              ORDER BY updated_at DESC
              LIMIT @limit OFFSET @offset
              """
            : """
              SELECT id, from_lang, to_lang, source_text, translated_text, latency_ms, hit_count, created_at, updated_at
              FROM translation_history
              ORDER BY updated_at DESC
              LIMIT @limit OFFSET @offset
              """;

        var items = new List<HistoryRecord>();
        await using (var cmd = new NpgsqlCommand(listSql, conn))
        {
            if (hasQuery) cmd.Parameters.AddWithValue("q", like);
            cmd.Parameters.AddWithValue("limit", limit);
            cmd.Parameters.AddWithValue("offset", offset);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new HistoryRecord(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetInt64(5),
                    reader.GetInt32(6),
                    reader.GetFieldValue<DateTimeOffset>(7),
                    reader.GetFieldValue<DateTimeOffset>(8)));
            }
        }

        return (items, total);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        await using var cmd = _dataSource.CreateCommand("DELETE FROM translation_history WHERE id = @id");
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<List<QuizWord>> FetchQuizWordsAsync(int days = 7, int maxWords = 20, CancellationToken ct = default)
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, days));
        var recent = new List<HistoryRecord>();
        var older = new List<HistoryRecord>();

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT id, from_lang, to_lang, source_text, translated_text, latency_ms, hit_count, created_at, updated_at
            FROM translation_history
            WHERE updated_at >= @cutoff
            ORDER BY updated_at DESC
            LIMIT 300
            """, conn))
        {
            cmd.Parameters.AddWithValue("cutoff", cutoff);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                recent.Add(ReadRecord(reader));
            }
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT id, from_lang, to_lang, source_text, translated_text, latency_ms, hit_count, created_at, updated_at
            FROM translation_history
            WHERE updated_at < @cutoff
            ORDER BY hit_count DESC, updated_at DESC
            LIMIT 300
            """, conn))
        {
            cmd.Parameters.AddWithValue("cutoff", cutoff);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                older.Add(ReadRecord(reader));
            }
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var selected = new List<QuizWord>();

        foreach (var (isRecent, list) in new[] { (true, recent), (false, older) })
        {
            foreach (var r in list)
            {
                var pair = ExtractEnglishPair(r);
                if (pair == null) continue;
                var (en, zh) = pair.Value;
                if (!seen.Add(en)) continue;

                selected.Add(new QuizWord(en, zh, r.HitCount, r.UpdatedAt, isRecent));
                if (selected.Count >= maxWords)
                    return selected;
            }
        }

        return selected;
    }

    public async Task LogQuizAsync(
        int wordCount, string pdfPath, string? emailedTo, string status, string message, CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO quiz_logs (id, created_at, word_count, pdf_path, emailed_to, status, message)
            VALUES (@id, @ts, @wc, @path, @to, @status, @msg)
            """;

        await using var cmd = _dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("ts", DateTimeOffset.UtcNow);
        cmd.Parameters.AddWithValue("wc", wordCount);
        cmd.Parameters.AddWithValue("path", pdfPath);
        cmd.Parameters.AddWithValue("to", emailedTo ?? string.Empty);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.AddWithValue("msg", message);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static HistoryRecord ReadRecord(NpgsqlDataReader r) => new(
        r.GetString(0),
        r.GetString(1),
        r.GetString(2),
        r.GetString(3),
        r.GetString(4),
        r.GetInt64(5),
        r.GetInt32(6),
        r.GetFieldValue<DateTimeOffset>(7),
        r.GetFieldValue<DateTimeOffset>(8));

    private static (string English, string Chinese)? ExtractEnglishPair(HistoryRecord row)
    {
        string en, zh;
        if (row.FromLang.StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            en = row.SourceText;
            zh = row.TranslatedText;
        }
        else if (row.FromLang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            en = row.TranslatedText;
            zh = row.SourceText;
        }
        else
        {
            return null;
        }

        string enClean = en.Trim(' ', '.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '[', ']', '{', '}');
        if (!EnglishWordRegex.IsMatch(enClean))
            return null;

        if (enClean.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 4)
            return null;

        zh = zh.Trim();
        if (string.IsNullOrEmpty(zh))
            return null;

        return (enClean, zh);
    }
}
